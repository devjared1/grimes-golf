<#
.SYNOPSIS
  Fetches the programs the game needs to send video to browser players (docs/browser-play-plan.md, B4).

.DESCRIPTION
  MediaMTX (the video server) is downloaded at a pinned version and checked against its SHA-256, into
  tools/streaming/bin. A development run of the game finds it there; tools/export.ps1 copies it beside the exported
  game (dist/Grimes Golf/streaming).

  ffmpeg (the screen capture and encoder) is looked for on the PATH by the game. -Ffmpeg copies the one on this PC's
  PATH into tools/streaming/bin too, so the export carries it. Check its licence before giving the export to anyone:
  the common Windows builds of ffmpeg are GPL.

.EXAMPLE
  tools\streaming\get-tools.ps1
  tools\streaming\get-tools.ps1 -Ffmpeg
#>
param([switch]$Ffmpeg)
$ErrorActionPreference = 'Stop'

$mediaMtxVersion = 'v1.22.1'
$mediaMtxSha256 = '6e089bab90e6bc95ac1493665935c27c6f0c317df085785f14ed704c366b80a2'
$bin = Join-Path $PSScriptRoot 'bin'
New-Item -ItemType Directory -Force $bin | Out-Null

$mediaMtx = Join-Path $bin 'mediamtx.exe'
if (Test-Path $mediaMtx) { Write-Host "MediaMTX is already in $bin" }
else {
    $zip = Join-Path $bin 'mediamtx.zip'
    Write-Host "Downloading MediaMTX $mediaMtxVersion..."
    Invoke-WebRequest "https://github.com/bluenviron/mediamtx/releases/download/$mediaMtxVersion/mediamtx_${mediaMtxVersion}_windows_amd64.zip" -OutFile $zip -UseBasicParsing
    $hash = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($hash -ne $mediaMtxSha256) { Remove-Item $zip; throw "The MediaMTX download isn't the file expected (SHA-256 $hash)." }
    Expand-Archive $zip -DestinationPath (Join-Path $bin 'mediamtx') -Force
    Copy-Item (Join-Path $bin 'mediamtx\mediamtx.exe') $mediaMtx
    Copy-Item (Join-Path $bin 'mediamtx\LICENSE') (Join-Path $bin 'mediamtx-LICENSE.txt') -ErrorAction SilentlyContinue
    Remove-Item $zip
    Write-Host "MediaMTX $mediaMtxVersion is in $bin"
}

$onPath = Get-Command ffmpeg -ErrorAction SilentlyContinue
if ($Ffmpeg) {
    if (-not $onPath) { throw 'ffmpeg not found on the PATH. Install it: winget install Gyan.FFmpeg' }
    Copy-Item $onPath.Source (Join-Path $bin 'ffmpeg.exe') -Force
    Write-Host "Copied $($onPath.Source) to $bin. Check its licence before giving an export with it to anyone."
}
elseif (-not $onPath -and -not (Test-Path (Join-Path $bin 'ffmpeg.exe'))) {
    Write-Host 'ffmpeg is not on the PATH: the game needs it for video. Install it: winget install Gyan.FFmpeg' -ForegroundColor Yellow
}
