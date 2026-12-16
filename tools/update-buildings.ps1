<#
.SYNOPSIS
  Gives courses already made their buildings.json: the buildings round them with their heights, from the lidar their
  trees came from (class 6, buildings) and OpenStreetMap's footprints. The trees and ground aren't touched.

.DESCRIPTION
  For each course in the folder (or those -Only names), runs fetch-buildings.py on it (see the notes at its top): the
  OpenStreetMap buildings over its box (asked of the Overpass API, cached for a month), each measured by the lidar
  where it has building returns in it (else its height tags), and the buildings the lidar finds that OpenStreetMap
  doesn't have. The survey read is the one the course's trees came from, so nothing is chosen differently; a course
  without lidar trees gets the survey fetch-canopy.py would choose, if there is one.

  A ball comes off the buildings, so they're part of the course's fingerprint: a course whose buildings change plays
  differently, and players online need the same file. A buildings.json already there is backed up to -Backup first. Players get the
  buildings with the course's next version: -RaiseVersion raises the version of each course whose buildings changed
  (publish-courses.ps1 then carries buildings.json in the zipped course.json, as the scorecard is).

  The lidar is cached in -Cache, and deleted after each course unless the next one is part of the same club (the
  same name with -2, -3 after it), which reads the same survey; -KeepLidar keeps it all. What was found for each
  course goes into <Backup>\runs.csv.

.EXAMPLE
  ./tools/update-buildings.ps1 -Only bay-hill-golf-club
  ./tools/update-buildings.ps1 -Courses C:\courses -Backup D:\course-backups\buildings
#>
param(
    [string]$Courses = "",
    [string[]]$Only = @(),
    [string]$Backup = "",
    [string]$Cache = "",
    [switch]$RaiseVersion,
    [switch]$KeepLidar,
    [switch]$Skip   # leave courses that have a buildings.json already
)
$ErrorActionPreference = "Stop"
if (-not $Courses) { $Courses = Join-Path $PSScriptRoot "../courses" }
$Courses = [System.IO.Path]::GetFullPath($Courses)
if (-not $Backup) { $Backup = Join-Path $env:LOCALAPPDATA "SquareRange\course-backups\buildings-$(Get-Date -Format yyyyMMdd-HHmmss)" }
$Backup = [System.IO.Path]::GetFullPath($Backup)
if (-not $Cache) { $Cache = Join-Path $env:LOCALAPPDATA "SquareRange\ept-cache\update-buildings" }
$Cache = [System.IO.Path]::GetFullPath($Cache)
$python = @("python", "python3", "py") | Where-Object { Get-Command $_ -ErrorAction SilentlyContinue } | Select-Object -First 1
if (-not $python) { throw "Python 3 is needed (https://www.python.org/downloads/)." }
$script = Join-Path $PSScriptRoot "fetch-buildings.py"
$env:PYTHONIOENCODING = "utf-8"
New-Item -ItemType Directory -Force $Backup | Out-Null
$runs = Join-Path $Backup "runs.csv"

$Only = @($Only | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
$folders = @(Get-ChildItem $Courses -Directory | Where-Object { -not $_.Name.StartsWith('.') } |
    Where-Object { $Only.Count -eq 0 -or $Only -contains $_.Name } |
    Where-Object { (Test-Path (Join-Path $_.FullName "ground.dem")) -and (Test-Path (Join-Path $_.FullName "course.json")) } | Sort-Object Name)

function Club([string]$id) { $id -replace '-[0-9]+$', '' }

for ($i = 0; $i -lt $folders.Count; $i++) {
    $dir = $folders[$i]
    $id = $dir.Name
    $file = Join-Path $dir.FullName "buildings.json"
    if ($Skip -and (Test-Path $file)) { continue }
    Write-Host "[$($i + 1)/$($folders.Count)] $id"
    $old = if (Test-Path $file) { Get-Content -Raw $file } else { $null }
    if ($old) {
        New-Item -ItemType Directory -Force (Join-Path $Backup $id) | Out-Null
        Copy-Item $file (Join-Path $Backup $id)
    }
    $stats = Join-Path $Cache ".stats-$id.json"
    New-Item -ItemType Directory -Force $Cache | Out-Null
    $clock = [System.Diagnostics.Stopwatch]::StartNew()
    $ErrorActionPreference = "Continue"
    $lines = @(& $python -I $script "--course=$($dir.FullName)" "--cache=$Cache" "--stats=$stats" 2>&1 | ForEach-Object { "$_" })
    $ok = $LASTEXITCODE -eq 0
    $ErrorActionPreference = "Stop"
    $lines | Where-Object { $_ -match '^(OpenStreetMap:|Survey:|No lidar|  [0-9,]+ (building|unclassified single) returns|  the survey has|[0-9]+ OpenStreetMap buildings|No buildings|Couldn)' } |
        ForEach-Object { Write-Host "    $_" }
    $found = if ($ok -and (Test-Path $stats)) { Get-Content -Raw $stats | ConvertFrom-Json } else { $null }
    if (-not $found) { Write-Warning "    failed: $($lines | Select-Object -Last 1)" }
    $new = if (Test-Path $file) { Get-Content -Raw $file } else { $null }
    $changed = $ok -and ($new -ne $old)
    if ($changed -and $RaiseVersion) {
        $manifest = Join-Path $dir.FullName "course.json"
        if (-not (Test-Path (Join-Path $Backup "$id\course.json"))) {
            New-Item -ItemType Directory -Force (Join-Path $Backup $id) | Out-Null
            Copy-Item $manifest (Join-Path $Backup $id)
        }
        $entries = Get-Content -Raw $manifest | ConvertFrom-Json
        $entries.version = [int]$entries.version + 1
        [System.IO.File]::WriteAllText($manifest, ($entries | ConvertTo-Json -Depth 8))
    }
    [pscustomobject]@{
        When = (Get-Date -Format s); Id = $id; Result = $(if (-not $found) { "failed" } elseif ($changed) { "changed" } else { "unchanged" })
        Survey = $found.survey; Class6 = $found.class6; Osm = $found.osm; OsmLidar = $found.osm_lidar; OsmTags = $found.osm_tags; Lidar = $found.lidar
        Seconds = [int]$clock.Elapsed.TotalSeconds; Last = ($lines | Select-Object -Last 1)
    } | Export-Csv -LiteralPath $runs -Append -NoTypeInformation -Encoding utf8
    Remove-Item $stats -ErrorAction SilentlyContinue
    # The next course of the same club reads the same survey; anything else, a few courses' lidar would fill a small disk.
    $next = if ($i + 1 -lt $folders.Count) { $folders[$i + 1].Name } else { "" }
    if (-not $KeepLidar -and (Club $next) -ne (Club $id)) {
        Get-ChildItem $Cache -Directory -ErrorAction SilentlyContinue | ForEach-Object { Remove-Item -Recurse -Force $_.FullName }
    }
}
if (-not $KeepLidar -and (Test-Path $Cache)) { Remove-Item -Recurse -Force $Cache }
Write-Host "`nBackups and runs.csv in $Backup"
