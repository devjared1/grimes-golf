<#
.SYNOPSIS
  Finds the trees on a golf course (single trees, groups of 2-5 and dense woods) from USGS 3DEP lidar, or NOAA's
  coastal lidar where 3DEP has none (or only a much older survey).

.DESCRIPTION
  The tree counterpart of fetch-elevation.ps1. The same lidar surveys the elevation comes from record the tops of
  trees as well as the ground: canopy height = highest return - ground. Tree tops are the peaks of the canopy, each
  with its height and crown radius, and trees whose crowns touch are grouped (single, group of 2-5, dense woods).

  The work is done by fetch-canopy.py (see the notes at its top), which needs Python 3 with numpy and laspy[lazrs]
  (Pillow too for -Preview); this script checks for them, and -Install installs them for the current user. Only the
  lidar over the box is downloaded (from the public USGS Entwine point tiles on AWS), and it's cached, so runs
  with other settings don't download it again. The whole Deer Run box is several hundred MB the first time.

  Where 3DEP has no survey over the box published as Entwine point tiles, or NOAA's Digital Coast has one at least
  six years newer, the lidar is NOAA's (its public bucket noaa-nos-coastal-lidar-pds). -GroundOut also keeps the
  survey's ground (from its ground returns) where the 3DEP elevation service has only coarse data over the box (cells
  over 3 world units), for make-course.ps1 to put into ground.dem. -CcapFallback estimates the trees from NOAA C-CAP's
  1 m tree canopy, or ESA WorldCover's 10 m tree cover where C-CAP has none, where no lidar covers the box at all (positions over the canopy, heights a regional default; the
  file says they're estimated).

  Writes a gzipped CSV, one row per tree: lat,lon,height_m,crown_m,cluster,kind.
  3DEP lidar is public domain (U.S. Geological Survey); NOAA's lidar and C-CAP are public domain too (U.S. government),
  credited to NOAA's Office for Coastal Management as a courtesy in the file's first line. ESA WorldCover is CC BY 4.0:
  its credit is in the file too, and the game shows it.

.EXAMPLE
  ./tools/fetch-canopy.ps1                               # Deer Run, Moulton AL (the default)
  ./tools/fetch-canopy.ps1 -Install                      # first time: install the Python packages
  ./tools/fetch-canopy.ps1 -Preview                      # also a PNG of the canopy with the trees marked
  ./tools/fetch-canopy.ps1 -Bbox "-87.318,34.425,-87.310,34.430" -Out "$env:TEMP/test.trees.csv.gz" -Preview
#>
param(
    [string]$Bbox = "-87.335,34.415,-87.298,34.442",   # west,south,east,north (same box as fetch-osm-course.ps1)
    [string]$Out = "$PSScriptRoot/../src/GrimesGolf.Godot/courses/deer-run/trees.csv.gz",
    [string]$Project = "",                             # lidar survey (EPT name); default: the newest over the box
    [double]$CellSize = 1.0,                           # canopy grid cell size
    [double]$Density = 6,                              # lidar points per square world unit to download
    [double]$MinHeight = 4,                            # shortest tree counted, world units
    [string]$Cache = "",                               # where downloaded lidar is kept (default: %LOCALAPPDATA%\SquareRange\ept-cache)
    [string]$GroundOut = "",                           # also keep the lidar's ground here (.npz) if the elevation service's is coarse
    [switch]$CcapFallback,                             # estimate the trees from NOAA C-CAP's canopy where there's no lidar
    [switch]$NoNoaa,                                   # 3DEP's lidar only
    [switch]$Preview,
    [switch]$Install
)
$ErrorActionPreference = "Stop"

# "python" first, so an activated virtual environment is the one used.
$python = @("python", "python3", "py") | Where-Object { Get-Command $_ -ErrorAction SilentlyContinue } | Select-Object -First 1
if (-not $python) { throw "Python 3 is needed (https://www.python.org/downloads/)." }
$packages = @("numpy", "laspy[lazrs]") + $(if ($Preview) { @("pillow") } else { @() })
if ($Install) {
    & $python -m pip install --user --upgrade @packages
    if ($LASTEXITCODE -ne 0) { throw "pip couldn't install $($packages -join ', ')." }
}
$check = "import numpy, laspy, lazrs" + $(if ($Preview) { ", PIL" } else { "" })
# (Windows PowerShell turns a native program's error output into an exception under "Stop", so relax it for the check.)
$ErrorActionPreference = "Continue"
& $python -c $check 2>&1 | Out-Null
$missing = $LASTEXITCODE -ne 0
$ErrorActionPreference = "Stop"
if ($missing) {
    throw "Python packages missing: run with -Install, or: $python -m pip install --user $($packages -join ' ')"
}

$inv = [Globalization.CultureInfo]::InvariantCulture
# -I: Python takes no modules from the current folder or the environment (the script reads downloaded files).
$arguments = @(
    "-I", "$PSScriptRoot/fetch-canopy.py", "--bbox=$Bbox", "--out=$([System.IO.Path]::GetFullPath($Out))",
    "--cell-size=$($CellSize.ToString($inv))", "--density=$($Density.ToString($inv))", "--min-height=$($MinHeight.ToString($inv))"
)
if ($Project) { $arguments += "--project=$Project" }
if ($Cache) { $arguments += "--cache=$([System.IO.Path]::GetFullPath($Cache))" }
if ($GroundOut) { $arguments += "--ground-out=$([System.IO.Path]::GetFullPath($GroundOut))" }
if ($CcapFallback) { $arguments += "--ccap-fallback" }
if ($NoNoaa) { $arguments += "--no-noaa" }
if ($Preview) { $arguments += "--preview" }
$env:PYTHONIOENCODING = "utf-8"
& $python @arguments
if ($LASTEXITCODE -ne 0) { throw "fetch-canopy.py failed." }
