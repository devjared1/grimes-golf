<#
.SYNOPSIS
  Downloads the land around a golf course for the scenery: coarse elevation and land cover for a few kilometers each way.

.DESCRIPTION
  Makes two optional course files, both scenery only (the game plays the same without them, drawing flat ground
  beyond the course):

    horizon.dem    Ground heights at about 10 m cells, in the same .dem format as ground.dem (see fetch-elevation.ps1),
                   for the course's box grown by -MarginKm on every side.
    horizon.cover  What covers that land (forest, pasture, water, towns) at 30 m cells: gzipped, "SQCOV1", width, height,
                   west/south/east/north edges, then a byte per cell (rows north to south) holding an NLCD class code,
                   and after the cells, where data that must be credited went into either file, "CREDIT", its length
                   and the credit's text (the app shows it beside the map's).

  Where the data comes from depends on where the course is (-Source, worked out from the box's middle):

    conus    The lower 48: heights from the USGS 3D Elevation Program, land cover from the USGS Annual National Land
             Cover Database. Both public domain.
    alaska   Heights from USGS 3DEP (which covers Alaska, more coarsely); land cover from the CEC's North American Land
             Change Monitoring System 2010 at 30 m (the same USFS server as the NLCD; it covers Canada and Mexico too).
             MRLC's NLCD Alaska service wasn't answering when this was written.
    hawaii   Heights from USGS 3DEP; land cover from NOAA's C-CAP regional land cover (30 m, public domain).
    world    Anywhere else: heights from the Copernicus 30 m model (GLO-30) and land cover from ESA WorldCover 2021
             (10 m, read at 20 m), both from the AWS open data buckets with no account or key.

  Where the national data has a gap (out at sea, or over a border), the Copernicus heights and WorldCover classes fill
  it; if 3DEP or the land cover service doesn't answer at all, they stand in for it entirely. Open sea, where neither
  has a file, is sea level and water. The other products' classes are mapped onto NLCD codes by the tables in
  GeoRaster.cs (Cover), so the app reads every source the same way.

  Copernicus and WorldCover data must be credited (GeoRaster.cs, World.DemCredit and CoverCredit); the credit goes into
  horizon.cover whenever either was used, and the app shows it with the course's map credit.

  Every request has a timeout and a few retries with growing waits, and -MaxSeconds bounds the whole run: it finishes
  or fails with a reason, never hangs.

.EXAMPLE
  ./tools/fetch-horizon.ps1                          # Deer Run, Moulton AL (the default)
  ./tools/fetch-horizon.ps1 -Bbox "-87.335,34.415,-87.298,34.442" -Out src/GrimesGolf.Godot/courses/deer-run
  ./tools/fetch-horizon.ps1 -Bbox "-149.8321,61.1192,-149.8003,61.1342" -Out courses/anchorage-golf-course
#>
param(
    [string]$Bbox = "-87.335,34.415,-87.298,34.442",   # the course's box: west,south,east,north (as for fetch-elevation.ps1)
    [string]$Out = "$PSScriptRoot/../src/GrimesGolf.Godot/courses/deer-run",   # the course folder
    [double]$MarginKm = 4,                             # how far past the box to reach
    [double]$CellSize = 10,                            # elevation cell size, world units
    [ValidateSet("auto", "conus", "alaska", "hawaii", "world")][string]$Source = "auto",
    [int]$MaxSeconds = 300                             # the most the whole run may take
)
$ErrorActionPreference = "Stop"
$inv = [Globalization.CultureInfo]::InvariantCulture

$w, $s, $e, $n = $Bbox.Split(',') | ForEach-Object { [double]::Parse($_, $inv) }
$lat = ($s + $n) / 2; $lon = ($w + $e) / 2
if ($Source -eq "auto") {
    $Source = if ($lat -ge 18.5 -and $lat -le 22.6 -and $lon -ge -160.8 -and $lon -le -154.5) { "hawaii" }
              elseif ($lat -ge 51 -and ($lon -le -129.9 -or $lon -ge 172)) { "alaska" }
              elseif ($lat -ge 24.3 -and $lat -le 49.5 -and $lon -ge -125 -and $lon -le -66.8) { "conus" }
              else { "world" }
}
$midLat = $lat * [Math]::PI / 180
# 111320 and 110950: world units per degree of longitude (at the equator) and of latitude.
$dLon = $MarginKm * 1000 / (111320 * [Math]::Cos($midLat))
$dLat = $MarginKm * 1000 / 110950
$w -= $dLon; $e += $dLon; $s -= $dLat; $n += $dLat
$big = (($w, $s, $e, $n) | ForEach-Object { $_.ToString("0.#####", $inv) }) -join ','
$folder = [System.IO.Path]::GetFullPath($Out)
New-Item -ItemType Directory -Force -Path $folder | Out-Null

Add-Type -Path "$PSScriptRoot/GeoRaster.cs"
$net = [GrimesGolf.Tools.Net]
$started = [DateTime]::UtcNow
$deadline = $started.AddSeconds($MaxSeconds)
$net::Deadline = $deadline
$net::TimeoutMs = 120000
$net::Log.Clear()
function Show-Log { $net::Log | ForEach-Object { Write-Host $_ }; $net::Log.Clear() }
$credits = [System.Collections.Generic.List[string]]::new()
Write-Host "The land around $Bbox ($Source)"

# Written beside the real files and only put in their place once both are made, so a failed run leaves none half-made.
$demPart = Join-Path $folder "horizon.dem.part"
$coverPart = Join-Path $folder "horizon.cover.part"
try {
    # --- Heights ---
    $width = [int][Math]::Ceiling(($e - $w) * 111320 * [Math]::Cos($midLat) / $CellSize)
    $height = [int][Math]::Ceiling(($n - $s) * 110950 / $CellSize)
    $grid = $null
    if ($Source -ne "world") {
        $service = "https://elevation.nationalmap.gov/arcgis/rest/services/3DEPElevation/ImageServer/exportImage"
        $query = "bbox=$big&bboxSR=4326&imageSR=4326&size=$width,$height&format=tiff&pixelType=F32&compression=LZ77" +
                 "&noDataInterpretation=esriNoDataMatchAny&interpolation=RSP_BilinearInterpolation&f=image"
        Write-Host "Requesting $width x $height elevation grid from USGS 3DEP"
        # (Time is kept back for the land cover, and for the Copernicus model should 3DEP not answer.)
        $net::Deadline = $deadline.AddSeconds(-[Math]::Min(100, $MaxSeconds * 0.4))
        try {
            $tif = $net::Get("$service`?$query", 0, -1, "USGS 3DEP", 5)
            if ($tif) { $grid = [GrimesGolf.Tools.Tiff]::Read($tif) }
        }
        catch { Write-Host "USGS 3DEP failed ($($_.Exception.Message)); using the Copernicus model instead" }
        Show-Log
        $net::Deadline = $deadline
    }
    $fill = $null
    if ($grid) {
        # Out at sea (and over a border) 3DEP has no heights: the Copernicus model fills them, at sea level over open sea.
        $gaps = $grid.MissingHeights()
        if ($gaps -gt 0) {
            Write-Host "$gaps cells without heights; filling them from the Copernicus model"
            try { $fill = [GrimesGolf.Tools.World]::Heights($grid.West, $grid.South, $grid.East, $grid.North, $grid.Width, $grid.Height) }
            catch { Write-Host "The Copernicus model couldn't be read ($($_.Exception.Message)); filling from the neighboring cells" }
            Show-Log
        }
    }
    else {
        Write-Host "Reading $width x $height heights from the Copernicus 30 m model (AWS open data)"
        $grid = [GrimesGolf.Tools.World]::Heights($w, $s, $e, $n, $width, $height)
        Show-Log
        $credits.Add([GrimesGolf.Tools.World]::DemCredit)
    }
    $summary = [GrimesGolf.Tools.Dem]::Write($grid, $demPart, $true, $fill)
    if ([GrimesGolf.Tools.Dem]::UsedFill -and -not $credits.Contains([GrimesGolf.Tools.World]::DemCredit)) { $credits.Add([GrimesGolf.Tools.World]::DemCredit) }
    Write-Host "Heights: $summary"

    # --- Land cover, at its own 30 m cells; nearest-neighbor, since the values are class codes ---
    $width = [int][Math]::Ceiling(($e - $w) * 111320 * [Math]::Cos($midLat) / 30)
    $height = [int][Math]::Ceiling(($n - $s) * 110950 / 30)
    $services = @{
        conus  = @("https://imagery.geoplatform.gov/iipp/rest/services/Vegetation/USFS_EDW_NLCD_Landcover_CONUS/ImageServer/exportImage", "nlcd", "USGS Annual NLCD")
        alaska = @("https://imagery.geoplatform.gov/iipp/rest/services/Vegetation/USFS_EDW_CEC_LandCoverOfNorthAmerica_2010/ImageServer/exportImage", "cec", "CEC North American land cover 2010")
        hawaii = @("https://coast.noaa.gov/arcgis/rest/services/Landcover/CCAP_Regional_Landcover/ImageServer/exportImage", "ccap", "NOAA C-CAP regional land cover")
    }
    $cover = $null; $codes = $null
    if ($services.ContainsKey($Source)) {
        $url, $table, $name = $services[$Source]
        Write-Host "Requesting $width x $height land cover grid from $name"
        $query = "bbox=$big&bboxSR=4326&imageSR=4326&size=$width,$height&format=tiff&pixelType=U8&interpolation=RSP_NearestNeighbor&f=image"
        $net::Deadline = $deadline.AddSeconds(-[Math]::Min(45, $MaxSeconds * 0.2))
        try {
            $tif = $net::Get("$url`?$query", 0, -1, $name, 5)
            if ($tif) {
                $cover = [GrimesGolf.Tools.Tiff]::Read($tif)
                $codes = [GrimesGolf.Tools.Cover]::Map($cover.B, $table)
            }
        }
        catch { Write-Host "$name failed ($($_.Exception.Message)); using ESA WorldCover instead" }
        Show-Log
        $net::Deadline = $deadline
    }
    if (-not $cover) {
        # The grid the classes are put on: the box at 30 m cells.
        $cover = New-Object GrimesGolf.Tools.Grid
        $cover.Width = $width; $cover.Height = $height; $cover.West = $w; $cover.North = $n
        $cover.DX = ($e - $w) / $width; $cover.DY = ($n - $s) / $height
        Write-Host "Reading $width x $height land cover cells from ESA WorldCover (AWS open data)"
        $codes = [GrimesGolf.Tools.World]::Classes($cover)
        Show-Log
        $credits.Add([GrimesGolf.Tools.World]::CoverCredit)
    }
    else {
        # Gaps (the sea beyond the survey's edge, a border): WorldCover's classes.
        $gaps = [GrimesGolf.Tools.Cover]::Missing($codes)
        if ($gaps -gt 0) {
            Write-Host "$gaps cells without land cover; filling them from ESA WorldCover"
            try {
                $used = [GrimesGolf.Tools.Cover]::FillGaps($codes, [GrimesGolf.Tools.World]::Classes($cover))
                if ($used -gt 0) { $credits.Add([GrimesGolf.Tools.World]::CoverCredit) }
            }
            catch { Write-Host "ESA WorldCover couldn't be read ($($_.Exception.Message)); leaving them unknown" }
            Show-Log
        }
    }
    $none = [GrimesGolf.Tools.Cover]::Missing($codes)
    if ($none -gt $codes.Length / 2) { throw "Most of the area has no land cover data." }
    $credit = $credits -join "`n"
    $summary = [GrimesGolf.Tools.Cover]::Write($coverPart, $cover, $codes, $credit)
    Write-Host "Land cover: $summary"

    Move-Item -Force $demPart (Join-Path $folder "horizon.dem")
    Move-Item -Force $coverPart (Join-Path $folder "horizon.cover")
    if ($credit) { Write-Host "Credit: $($credit -replace "`n", '; ')" }
    Write-Host "-> $folder in $([int]([DateTime]::UtcNow - $started).TotalSeconds) s"
}
finally {
    Remove-Item $demPart, $coverPart -ErrorAction SilentlyContinue
}
