<#
.SYNOPSIS
  Downloads ground elevation for a golf course from the USGS 3D Elevation Program (3DEP), or abroad the Copernicus model, and saves it compactly.

.DESCRIPTION
  Asks the USGS 3DEP elevation service (best available resolution: about 3 ft from lidar where flown) to export a GeoTIFF of
  just the bounding box, then converts it to the app's .dem format: a gzipped grid of heights in hundredths of a world unit
  (delta-encoded along each row), with the grid's latitude/longitude edges. Rows run north to south.

  Every request has a timeout and is tried again a few times with growing waits; -MaxSeconds is the most the whole run
  may take, after which it stops with an error rather than waiting on a server that doesn't answer.

  Outside the United States 3DEP has nothing, so the heights come from the Copernicus 30 m model (GLO-30, AWS open
  data, no account or key). That has the lie of the land and not much more: no bunkers, mounds or green contours, and
  it is of the surface, so woods and buildings stand up as low hills. They're smoothed over a cell or so, as 30 m
  steps would show in the ground. It must be credited: fetch-horizon.ps1 uses the same model there and puts the credit
  into horizon.cover, which the app shows.

  3DEP data is public domain (U.S. Geological Survey). The reading and writing is in GeoRaster.cs beside this script.

.EXAMPLE
  ./tools/fetch-elevation.ps1                          # Deer Run, Moulton AL (the default)
  ./tools/fetch-elevation.ps1 -Bbox "-87.335,34.415,-87.298,34.442" -Out src/GrimesGolf.Godot/courses/deer-run/ground.dem
#>
param(
    [string]$Bbox = "-87.335,34.415,-87.298,34.442",   # west,south,east,north (same box as fetch-osm-course.ps1)
    [string]$Out = "$PSScriptRoot/../src/GrimesGolf.Godot/courses/deer-run/ground.dem",
    [double]$CellSize = 1.0,                           # target cell size, world units
    # Heights to a tenth of a world unit where they span more than 650 (the land around a course beside big mountains;
    # too coarse for the ground a ball rolls on). Written as "SQDEM2", which versions of the app before it can't read.
    [switch]$Coarse,
    [int]$MaxSeconds = 900                             # the most the whole run may take
)
$ErrorActionPreference = "Stop"
$inv = [Globalization.CultureInfo]::InvariantCulture

$w, $s, $e, $n = $Bbox.Split(',') | ForEach-Object { [double]::Parse($_, $inv) }
$midLat = ($s + $n) / 2 * [Math]::PI / 180
# 111320 and 110950: world units per degree of longitude (at the equator) and of latitude.
$width = [int][Math]::Ceiling(($e - $w) * 111320 * [Math]::Cos($midLat) / $CellSize)
$height = [int][Math]::Ceiling(($n - $s) * 110950 / $CellSize)
if ($width -gt 8000 -or $height -gt 8000) { throw "Area too large for one request ($width x $height cells); use a smaller box or larger -CellSize." }

Add-Type -Path "$PSScriptRoot/GeoRaster.cs"
[GrimesGolf.Tools.Net]::Deadline = [DateTime]::UtcNow.AddSeconds($MaxSeconds)
[GrimesGolf.Tools.Net]::TimeoutMs = 240000
[GrimesGolf.Tools.Net]::Log.Clear()

$abroad = [GrimesGolf.Tools.World]::SourceAt(($s + $n) / 2, ($w + $e) / 2) -eq "world"
if ($abroad) {
    Write-Host "Reading $width x $height ground heights from the Copernicus 30 m model (AWS open data; 3DEP has nothing here)"
    try { $grid = [GrimesGolf.Tools.World]::Heights($w, $s, $e, $n, $width, $height) }
    finally { [GrimesGolf.Tools.Net]::Log | ForEach-Object { Write-Host $_ } }
    [GrimesGolf.Tools.World]::Smooth($grid, 30 / $CellSize)
}
else {
# f=image sends the GeoTIFF itself; LZ77 asks for it compressed (it comes as LZW), about half the size.
$service = "https://elevation.nationalmap.gov/arcgis/rest/services/3DEPElevation/ImageServer/exportImage"
$query = "bbox=$Bbox&bboxSR=4326&imageSR=4326&size=$width,$height&format=tiff&pixelType=F32&compression=LZ77" +
         "&noDataInterpretation=esriNoDataMatchAny&interpolation=RSP_BilinearInterpolation&f=image"
Write-Host "Requesting $width x $height elevation grid from USGS 3DEP"
try {
    # The service often times out on a first request for an area, then manages it.
    $tif = [GrimesGolf.Tools.Net]::Get("$service`?$query", 0, -1, "USGS 3DEP", 5)
    if ($null -eq $tif) { throw "USGS 3DEP: the service wasn't found." }
}
finally {
    [GrimesGolf.Tools.Net]::Log | ForEach-Object { Write-Host $_ }
}
$grid = [GrimesGolf.Tools.Tiff]::Read($tif)
}
$full = [System.IO.Path]::GetFullPath($Out)
New-Item -ItemType Directory -Force -Path (Split-Path $full) | Out-Null
$summary = [GrimesGolf.Tools.Dem]::Write($grid, $full, [bool]$Coarse, $null)
Write-Host "$summary -> $full ($([Math]::Round((Get-Item $full).Length / 1MB, 1)) MB)"
