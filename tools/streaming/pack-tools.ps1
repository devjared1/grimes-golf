<#
.SYNOPSIS
  Zips the programs that send video to browser players, for the game to download the first time they're needed, and
  with -Upload puts the zip on the "streaming" GitHub release.

.DESCRIPTION
  Takes MediaMTX and the LGPL ffmpeg from tools/streaming/bin (fetched here by get-tools.ps1 -Ffmpeg) with their
  licences and the note of where ffmpeg's source is, and writes dist/streaming/video-programs-<version>.zip.

  The game (VideoPrograms.cs in GrimesGolf.Core) only takes the very zip it was built for, by size and SHA-256: this
  prints both. A new zip therefore needs a new -Version, with its numbers put in VideoPrograms.cs; the zips before it
  stay on the release, because the versions of the app already out ask for those.

  -Upload refuses a zip that isn't the one VideoPrograms.cs names, and never replaces one that's up. It needs the
  GitHub CLI (gh), signed in.

.EXAMPLE
  tools\streaming\pack-tools.ps1
  tools\streaming\pack-tools.ps1 -Upload      # sends the zip made before, without making it again
#>
param([int]$Version = 1, [switch]$Upload)
$ErrorActionPreference = 'Stop'

$root = (Resolve-Path "$PSScriptRoot/../..").Path
$name = "video-programs-$Version.zip"
$zip = "$root/dist/streaming/$name"

if (-not $Upload) {
    & "$PSScriptRoot/get-tools.ps1" -Ffmpeg
    $bin = Join-Path $PSScriptRoot 'bin'
    # (A MediaMTX fetched before its licence was copied beside it still has it in the folder it was unpacked to.)
    $mediaMtxLicence = @("$bin/mediamtx-LICENSE.txt", "$bin/mediamtx/LICENSE") | Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $mediaMtxLicence) { throw "MediaMTX's licence isn't in ${bin}: delete mediamtx.exe there and run this again." }
    $files = [ordered]@{
        'mediamtx.exe'         = "$bin/mediamtx.exe"
        'mediamtx-LICENSE.txt' = $mediaMtxLicence
        'ffmpeg.exe'           = "$bin/ffmpeg.exe"
        'ffmpeg-LICENSE.txt'   = "$bin/ffmpeg-LICENSE.txt"
        'ffmpeg-SOURCE.txt'    = "$bin/ffmpeg-SOURCE.txt"
        'GPL-3.0.txt'          = "$PSScriptRoot/GPL-3.0.txt"      # (the LGPL is written as additions to it)
    }
    New-Item -ItemType Directory -Force (Split-Path $zip) | Out-Null
    if (Test-Path $zip) { Remove-Item $zip }
    Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
    $archive = [IO.Compression.ZipFile]::Open($zip, 'Create')
    try {
        foreach ($file in $files.GetEnumerator()) {
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, (Resolve-Path $file.Value).Path, $file.Key, 'Optimal') | Out-Null
        }
    }
    finally { $archive.Dispose() }
}

if (-not (Test-Path $zip)) { throw "There's no ${zip}: run this without -Upload first." }
$bytes = (Get-Item $zip).Length
$hash = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLowerInvariant()
Write-Host "$zip"
Write-Host "Bytes:   $bytes"
Write-Host "SHA-256: $hash"
$code = (Get-Content "$root/src/GrimesGolf.Core/VideoPrograms.cs" -Raw) -replace '_', ''
$named = $code.Contains($name) -and $code.Contains("$bytes") -and $code.Contains($hash)
if (-not $named) { Write-Host "This isn't the zip VideoPrograms.cs names: put its name, size and hash there." -ForegroundColor Yellow }
if (-not $Upload) { return }

if (-not $named) { throw 'Nothing was uploaded.' }
$ErrorActionPreference = 'Continue'
gh release view streaming *> $null
$exists = $LASTEXITCODE -eq 0
$ErrorActionPreference = 'Stop'
if (-not $exists) {
    gh release create streaming --prerelease --title 'Video for browser players' --notes 'MediaMTX (MIT) and FFmpeg (LGPL 3 or later, unmodified), which Grimes Golf downloads the first time remote players are switched on. Their licences, and where to get their source, are in the zip.'
    if ($LASTEXITCODE -ne 0) { throw "Couldn't create the release." }
}
# (Without --clobber: one that's up is what apps already out ask for.)
gh release upload streaming $zip
if ($LASTEXITCODE -ne 0) { throw "Couldn't upload $name (is it up already?)." }
Write-Host 'Published.'
