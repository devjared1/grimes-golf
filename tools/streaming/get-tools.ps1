<#
.SYNOPSIS
  Fetches the programs the game needs to send video to browser players (docs/browser-play-plan.md, B4).

.DESCRIPTION
  MediaMTX (the video server) is downloaded at a pinned version and checked against its SHA-256, into
  tools/streaming/bin. A development run of the game finds it there; tools/export.ps1 copies it beside the exported
  game (dist/Grimes Golf/streaming).

  ffmpeg (the capture and encoder) is looked for there too, then on the PATH. -Ffmpeg downloads a pinned LGPL build
  of it (BtbN's, about 180 MB) into tools/streaming/bin with its licence, so the export carries one that can be
  given to anyone: the common Windows builds of ffmpeg (winget's among them) are GPL. The LGPL build has the
  graphics cards' encoders and OpenH264, and no x264.

.EXAMPLE
  tools\streaming\get-tools.ps1
  tools\streaming\get-tools.ps1 -Ffmpeg
#>
param([switch]$Ffmpeg)
$ErrorActionPreference = 'Stop'

$mediaMtxVersion = 'v1.22.1'
$mediaMtxSha256 = '6e089bab90e6bc95ac1493665935c27c6f0c317df085785f14ed704c366b80a2'
# The last build of a month, which BtbN keeps for two years (the daily ones go after a fortnight).
$ffmpegRelease = 'autobuild-2026-11-30-12-45'
$ffmpegBuild = 'ffmpeg-n9.1-7-gb19b76de55-win64-lgpl-9.1'
$ffmpegSha256 = 'b6542fbb6d391bab3c52f77210e2403b3804b90241c3099f8497d8f4ca772536'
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
$ffmpegExe = Join-Path $bin 'ffmpeg.exe'
$ffmpegNote = Join-Path $bin 'ffmpeg-SOURCE.txt'
if ($Ffmpeg) {
    # (The note says which build is there: one copied in by hand, or an older pin, is replaced.)
    if ((Test-Path $ffmpegExe) -and (Test-Path $ffmpegNote) -and (Get-Content $ffmpegNote -Raw).Contains($ffmpegBuild)) { Write-Host "ffmpeg ($ffmpegBuild) is already in $bin" }
    else {
        $zip = Join-Path $bin 'ffmpeg.zip'
        Write-Host "Downloading $ffmpegBuild (about 180 MB)..."
        $ProgressPreference = 'SilentlyContinue'   # (the progress bar makes a download this size many times slower)
        Invoke-WebRequest "https://github.com/BtbN/FFmpeg-Builds/releases/download/$ffmpegRelease/$ffmpegBuild.zip" -OutFile $zip -UseBasicParsing
        $hash = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($hash -ne $ffmpegSha256) { Remove-Item $zip; throw "The ffmpeg download isn't the file expected (SHA-256 $hash)." }
        $unpacked = Join-Path $bin 'ffmpeg'
        Expand-Archive $zip -DestinationPath $unpacked -Force
        Copy-Item (Join-Path $unpacked "$ffmpegBuild\bin\ffmpeg.exe") $ffmpegExe -Force
        Copy-Item (Join-Path $unpacked "$ffmpegBuild\LICENSE.txt") (Join-Path $bin 'ffmpeg-LICENSE.txt') -Force
        Set-Content $ffmpegNote -Encoding utf8 -Value @"
ffmpeg.exe is FFmpeg (https://ffmpeg.org), under the GNU Lesser General Public License, version 3 or later:
see ffmpeg-LICENSE.txt. Grimes Golf runs it as a separate program and is not linked with it.

This is the unmodified build $ffmpegBuild
from https://github.com/BtbN/FFmpeg-Builds/releases/tag/$ffmpegRelease
The scripts that built it, and through them the source of FFmpeg and of every library in it, are at
https://github.com/BtbN/FFmpeg-Builds (FFmpeg's own source: https://git.ffmpeg.org/ffmpeg.git).
You may replace ffmpeg.exe with any other build of FFmpeg 8.0 or later.
"@
        Remove-Item $zip
        Remove-Item $unpacked -Recurse -Force
        Write-Host "ffmpeg ($ffmpegBuild, LGPL) is in $bin"
    }
}
elseif (-not $onPath -and -not (Test-Path $ffmpegExe)) {
    Write-Host 'ffmpeg is not on the PATH: the game needs it for video. Run this again with -Ffmpeg to download it.' -ForegroundColor Yellow
}
