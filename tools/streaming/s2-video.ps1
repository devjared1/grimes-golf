<#
.SYNOPSIS
  Browser play, experiment S2 (docs/browser-play-plan.md): streams this PC's screen to a browser as WebRTC video.

.DESCRIPTION
  ffmpeg captures the screen and encodes it on the GPU; MediaMTX serves it as WebRTC. Start the game first, then
  this, and open the address it prints on a phone. Throwaway: the game will start these itself (milestone B4).

  What to write down:
    - Delay: run with -Clock and photograph this screen and the phone's together; the two clocks' difference.
    - Cost: the game's fps (F3 in the game) with this running and without.
    - TURN: with -Public, on a phone on cellular data (wifi off). If the page loads and the video never starts,
      that connection needs a TURN server; if it plays, it doesn't.

  Needs ffmpeg on the PATH (winget install Gyan.FFmpeg). MediaMTX is downloaded to tools/streaming/bin the first
  time. -Public needs cloudflared (winget install Cloudflare.cloudflared).

.EXAMPLE
  tools\streaming\s2-video.ps1                      # on your own network: http://<this PC>:8889/game
  tools\streaming\s2-video.ps1 -Public -Clock       # an https address that works from anywhere
#>
param(
    # Which screen (0 = the first).
    [int]$Monitor = 0,
    [ValidateSet('720p', '1080p')][string]$Quality = '720p',
    [int]$Fps = 30,
    # auto tries NVIDIA, then AMD, then Intel.
    [ValidateSet('auto', 'h264_nvenc', 'h264_amf', 'h264_qsv')][string]$Encoder = 'auto',
    # ddagrab is Desktop Duplication (cheap, all on the GPU); gdigrab is the old way (works everywhere, primary screen only).
    [ValidateSet('auto', 'ddagrab', 'gdigrab')][string]$Capture = 'auto',
    # Also give the page an https address on the internet (a Cloudflare quick tunnel), for a phone on cellular data.
    [switch]$Public,
    # Show a clock with milliseconds, for measuring the delay.
    [switch]$Clock
)
$ErrorActionPreference = 'Stop'

$mediaMtxVersion = 'v1.22.1'
$mediaMtxSha256 = '6e089bab90e6bc95ac1493665935c27c6f0c317df085785f14ed704c366b80a2'
$bin = Join-Path $PSScriptRoot 'bin'
New-Item -ItemType Directory -Force $bin | Out-Null

if (-not (Get-Command ffmpeg -ErrorAction SilentlyContinue)) { throw 'ffmpeg not found. Install it: winget install Gyan.FFmpeg' }

# ---- MediaMTX ------------------------------------------------------------------------------------
$mediaMtx = Join-Path $bin 'mediamtx.exe'
if (-not (Test-Path $mediaMtx)) {
    $zip = Join-Path $bin 'mediamtx.zip'
    Write-Host "Downloading MediaMTX $mediaMtxVersion..."
    Invoke-WebRequest "https://github.com/bluenviron/mediamtx/releases/download/$mediaMtxVersion/mediamtx_${mediaMtxVersion}_windows_amd64.zip" -OutFile $zip -UseBasicParsing
    $hash = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($hash -ne $mediaMtxSha256) { Remove-Item $zip; throw "The MediaMTX download isn't the file expected (SHA-256 $hash)." }
    Expand-Archive $zip -DestinationPath (Join-Path $bin 'mediamtx') -Force
    Copy-Item (Join-Path $bin 'mediamtx\mediamtx.exe') $mediaMtx
    Remove-Item $zip
}

# Only ffmpeg on this PC may publish (a password made up for this run); anyone with the address may watch.
$secret = [guid]::NewGuid().ToString('N')
$config = Join-Path $bin 'mediamtx.yml'
@"
logLevel: info
rtsp: true
rtspTransports: [tcp]
rtspAddress: 127.0.0.1:8554
rtmp: false
hls: false
srt: false
moq: false
webrtc: true
webrtcAddress: :8889
webrtcLocalUDPAddress: :8189
# STUN tells MediaMTX this PC's public address, so a viewer outside the house can reach it without a forwarded port.
webrtcICEServers2:
  - url: stun:stun.l.google.com:19302
authInternalUsers:
  - user: publisher
    pass: $secret
    ips: ["127.0.0.1", "::1"]
    permissions:
      - action: publish
        path: game
  - user: any
    pass:
    ips: []
    permissions:
      - action: read
        path: game
paths:
  game:
    source: publisher
"@ | Set-Content $config -Encoding ascii

# ---- encoder -------------------------------------------------------------------------------------
function Test-Encoder([string]$name) {
    $p = Start-Process ffmpeg -ArgumentList "-hide_banner -nostdin -loglevel error -f lavfi -i color=black:s=1280x720:r=30 -frames:v 5 -c:v $name -f null -" `
        -NoNewWindow -PassThru -RedirectStandardError (Join-Path $bin 'probe.log') -RedirectStandardOutput (Join-Path $bin 'probe.out')
    $null = $p.Handle   # or Windows PowerShell forgets the exit code
    if (-not $p.WaitForExit(15000)) { $p.Kill(); return $false }
    return $p.ExitCode -eq 0
}
if ($Encoder -eq 'auto') {
    $Encoder = @('h264_nvenc', 'h264_amf', 'h264_qsv') | Where-Object { Test-Encoder $_ } | Select-Object -First 1
    if (-not $Encoder) { throw 'No GPU H.264 encoder works here (tried NVIDIA, AMD and Intel).' }
}
$height = if ($Quality -eq '1080p') { 1080 } else { 720 }
$bitrate = if ($Quality -eq '1080p') { '6M' } else { '3M' }
# No B-frames and a keyframe every 2 s: what a browser's WebRTC wants. Tuned for delay, not quality.
$tuning = switch ($Encoder) {
    'h264_nvenc' { '-preset p4 -tune ull -rc cbr' }
    'h264_amf' { '-usage ultralowlatency -rc cbr' }
    'h264_qsv' { '-preset veryfast -low_power 1' }
}
$encode = "-c:v $Encoder $tuning -b:v $bitrate -maxrate $bitrate -bufsize $bitrate -g $($Fps * 2) -bf 0"
$output = "-f rtsp -rtsp_transport tcp -pkt_size 1200 rtsp://publisher:$secret@127.0.0.1:8554/game"

function Get-CaptureArguments([string]$how) {
    if ($how -eq 'ddagrab') {
        # NVIDIA takes the frames straight from the GPU; the others get them by way of main memory, which costs a little.
        $filter = if ($Encoder -eq 'h264_nvenc') { "ddagrab=output_idx=${Monitor}:framerate=${Fps}:draw_mouse=0,scale_d3d11=width=trunc(iw*$height/ih/2)*2:height=${height}:format=nv12" }
                  else { "ddagrab=output_idx=${Monitor}:framerate=${Fps}:draw_mouse=0,hwdownload,format=bgra,scale=-2:${height},format=nv12" }
        return "-hide_banner -nostdin -f lavfi -i `"$filter`" $encode $output"
    }
    return "-hide_banner -nostdin -f gdigrab -framerate $Fps -draw_mouse 0 -i desktop -vf `"scale=-2:${height},format=nv12`" $encode $output"
}

# ---- run -----------------------------------------------------------------------------------------
$started = @()
function Start-Logged([string]$exe, [string]$arguments, [string]$name) {
    $p = Start-Process $exe -ArgumentList $arguments -NoNewWindow -PassThru `
        -RedirectStandardError (Join-Path $bin "$name.log") -RedirectStandardOutput (Join-Path $bin "$name.out")
    $script:started += $p
    return $p
}
function Get-LastProgress {
    $log = Join-Path $bin 'ffmpeg.log'
    if (-not (Test-Path $log)) { return $null }
    $text = Get-Content $log -Raw -ErrorAction SilentlyContinue
    if (-not $text) { return $null }
    return ($text -split "[\r\n]+" | Where-Object { $_ -match '^frame=' } | Select-Object -Last 1)
}

try {
    Start-Logged $mediaMtx "`"$config`"" 'mediamtx' | Out-Null
    Start-Sleep 1

    $ffmpeg = $null
    foreach ($how in $(if ($Capture -eq 'auto') { 'ddagrab', 'gdigrab' } else { $Capture })) {
        Remove-Item (Join-Path $bin 'ffmpeg.log') -ErrorAction SilentlyContinue
        Write-Host "Capturing with $how, encoding with $Encoder ($Quality, $Fps fps, $bitrate)..."
        $ffmpeg = Start-Logged 'ffmpeg' (Get-CaptureArguments $how) 'ffmpeg'
        # Desktop Duplication can sit waiting for a first frame for ever (seen with nothing on the screen moving).
        for ($i = 0; $i -lt 10 -and -not $ffmpeg.HasExited -and -not (Get-LastProgress); $i++) { Start-Sleep 1 }
        if (-not $ffmpeg.HasExited -and (Get-LastProgress)) { break }
        Write-Host "  no video from $how after 10 s." -ForegroundColor Yellow
        if (-not $ffmpeg.HasExited) { $ffmpeg.Kill() }
        $ffmpeg = $null
    }
    if (-not $ffmpeg) { throw "ffmpeg sent no video. See $(Join-Path $bin 'ffmpeg.log')" }

    Write-Host ''
    Get-NetIPAddress -AddressFamily IPv4 | Where-Object { $_.PrefixOrigin -in 'Dhcp', 'Manual' -and $_.IPAddress -notlike '169.254.*' } |
        ForEach-Object { Write-Host "On your network:  http://$($_.IPAddress):8889/game" -ForegroundColor Green }
    if ($Public) {
        if (-not (Get-Command cloudflared -ErrorAction SilentlyContinue)) { throw 'cloudflared not found. Install it: winget install Cloudflare.cloudflared' }
        Start-Logged 'cloudflared' 'tunnel --no-autoupdate --url http://localhost:8889' 'cloudflared' | Out-Null
        $url = $null
        for ($i = 0; $i -lt 30 -and -not $url; $i++) {
            Start-Sleep 1
            $text = Get-Content (Join-Path $bin 'cloudflared.log') -Raw -ErrorAction SilentlyContinue
            if ($text -match 'https://[a-z0-9-]+\.trycloudflare\.com') { $url = $Matches[0] }
        }
        if ($url) { Write-Host "From anywhere:    $url/game" -ForegroundColor Green }
        else { Write-Host "cloudflared gave no address. See $(Join-Path $bin 'cloudflared.log')" -ForegroundColor Yellow }
        Write-Host '  (Only the page and the handshake go through Cloudflare. The video goes straight from this PC to the phone.)'
    }
    if ($Clock) {
        $clock = Join-Path $bin 'clock.html'
        '<body style="margin:0;background:#000;color:#0f0;font:700 22vw monospace;display:grid;place-items:center;height:100vh"><div id=t></div><script>const t=document.getElementById("t");(function f(){const n=performance.timeOrigin+performance.now();t.textContent=new Date(n).toISOString().slice(17,23);requestAnimationFrame(f)})()</script>' |
            Set-Content $clock -Encoding ascii
        Start-Process $clock
    }
    Write-Host 'Ctrl+C to stop.'
    Write-Host ''

    while (-not $ffmpeg.HasExited) {
        Start-Sleep 2
        $line = Get-LastProgress
        if ($line -match 'fps=\s*([\d.]+).*drop=(\d+)') { Write-Host "`rencoding at $($Matches[1]) fps, $($Matches[2]) frames dropped   " -NoNewline }
    }
    Write-Host ''
    Write-Host "ffmpeg stopped. See $(Join-Path $bin 'ffmpeg.log')" -ForegroundColor Yellow
}
finally {
    foreach ($p in $started) { if (-not $p.HasExited) { try { $p.Kill() } catch { } } }
}
