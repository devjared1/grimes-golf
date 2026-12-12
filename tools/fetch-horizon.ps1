<#
.SYNOPSIS
  Downloads the land around a golf course for the scenery: coarse elevation and land cover for a few kilometers each way.

.DESCRIPTION
  Makes two optional course files, both scenery only (the game plays the same without them, drawing flat ground
  beyond the course):

    horizon.dem    Ground heights at about 10 m cells from the USGS 3D Elevation Program, in the same .dem format as
                   ground.dem (see fetch-elevation.ps1), for the course's box grown by -MarginKm on every side.
    horizon.cover  What covers that land (forest, pasture, water, towns), 30 m cells from the USGS Annual National Land
                   Cover Database: gzipped, "SQCOV1", width, height, west/south/east/north edges, then a byte per cell
                   (rows north to south) holding the NLCD class code.

  Both sources are public domain (U.S. Geological Survey) and cover the United States only.

.EXAMPLE
  ./tools/fetch-horizon.ps1                          # Deer Run, Moulton AL (the default)
  ./tools/fetch-horizon.ps1 -Bbox "-87.335,34.415,-87.298,34.442" -Out src/GrimesGolf.Godot/courses/deer-run
#>
param(
    [string]$Bbox = "-87.335,34.415,-87.298,34.442",   # the course's box: west,south,east,north (as for fetch-elevation.ps1)
    [string]$Out = "$PSScriptRoot/../src/GrimesGolf.Godot/courses/deer-run",   # the course folder
    [double]$MarginKm = 4,                             # how far past the box to reach
    [double]$CellSize = 10                             # elevation cell size, world units
)
$ErrorActionPreference = "Stop"
# (Windows PowerShell redraws its progress bar for every block it downloads, which slows a big download several times over.)
$ProgressPreference = "SilentlyContinue"
$inv = [Globalization.CultureInfo]::InvariantCulture

$w, $s, $e, $n = $Bbox.Split(',') | ForEach-Object { [double]::Parse($_, $inv) }
$midLat = ($s + $n) / 2 * [Math]::PI / 180
# 111320 and 110950: world units per degree of longitude (at the equator) and of latitude.
$dLon = $MarginKm * 1000 / (111320 * [Math]::Cos($midLat))
$dLat = $MarginKm * 1000 / 110950
$w -= $dLon; $e += $dLon; $s -= $dLat; $n += $dLat
$big = (($w, $s, $e, $n) | ForEach-Object { $_.ToString("0.#####", $inv) }) -join ','
$folder = [System.IO.Path]::GetFullPath($Out)
New-Item -ItemType Directory -Force -Path $folder | Out-Null

& "$PSScriptRoot/fetch-elevation.ps1" -Bbox $big -Out (Join-Path $folder "horizon.dem") -CellSize $CellSize -Coarse

# Land cover at its own 30 m cells; nearest-neighbor, since the values are class codes.
$width = [int][Math]::Ceiling(($e - $w) * 111320 * [Math]::Cos($midLat) / 30)
$height = [int][Math]::Ceiling(($n - $s) * 110950 / 30)
$service = "https://imagery.geoplatform.gov/iipp/rest/services/Vegetation/USFS_EDW_NLCD_Landcover_CONUS/ImageServer/exportImage"
$query = "bbox=$big&bboxSR=4326&imageSR=4326&size=$width,$height&format=tiff&pixelType=U8&interpolation=RSP_NearestNeighbor&f=json"
Write-Host "Requesting $width x $height land cover grid from USGS Annual NLCD"
$tif = [System.IO.Path]::GetTempFileName()
try {
    foreach ($try in 1..5) {
        try {
            $job = Invoke-RestMethod "$service`?$query" -TimeoutSec 300
            Invoke-WebRequest $job.href -OutFile $tif -UseBasicParsing -TimeoutSec 600
            break
        }
        catch {
            if ($try -eq 5) { throw }
            Write-Host "The land cover service didn't answer ($($_.Exception.Message)); trying again in 60 s"
            Start-Sleep 60
        }
    }

    Add-Type -Language CSharp -TypeDefinition @"
using System; using System.IO; using System.IO.Compression; using System.Linq;
public static class CoverConverter
{
    // Reads an uncompressed little-endian 8-bit GeoTIFF (tiled or stripped) in EPSG:4326 and writes the .cover format.
    public static string Convert(string tifPath, string outPath)
    {
        byte[] b = File.ReadAllBytes(tifPath);
        if (b[0] != 'I' || b[1] != 'I') throw new InvalidDataException("Expected a little-endian TIFF.");
        int ifd = BitConverter.ToInt32(b, 4), count = BitConverter.ToUInt16(b, ifd);
        int width = 0, height = 0, bits = 0, compression = 1, tileW = 0, tileH = 0, rowsPerStrip = 0;
        uint[] offsets = null; double[] scale = null, tie = null;
        Func<int, int, int, uint> val = (type, at, i) => type == 3 ? BitConverter.ToUInt16(b, at + 2 * i) : BitConverter.ToUInt32(b, at + 4 * i);
        for (int i = 0; i < count; i++)
        {
            int o = ifd + 2 + 12 * i, tag = BitConverter.ToUInt16(b, o), type = BitConverter.ToUInt16(b, o + 2);
            int n = BitConverter.ToInt32(b, o + 4), size = type == 3 ? 2 : type == 12 ? 8 : 4;
            int at = n * size <= 4 ? o + 8 : BitConverter.ToInt32(b, o + 8);
            switch (tag)
            {
                case 256: width = (int)val(type, at, 0); break;
                case 257: height = (int)val(type, at, 0); break;
                case 258: bits = (int)val(type, at, 0); break;
                case 259: compression = (int)val(type, at, 0); break;
                case 278: rowsPerStrip = (int)val(type, at, 0); break;
                case 322: tileW = (int)val(type, at, 0); break;
                case 323: tileH = (int)val(type, at, 0); break;
                case 273: case 324: offsets = new uint[n]; for (int k = 0; k < n; k++) offsets[k] = val(type, at, k); break;
                case 33550: scale = new double[n]; for (int k = 0; k < n; k++) scale[k] = BitConverter.ToDouble(b, at + 8 * k); break;
                case 33922: tie = new double[n]; for (int k = 0; k < n; k++) tie[k] = BitConverter.ToDouble(b, at + 8 * k); break;
            }
        }
        if (compression != 1 || bits != 8) throw new InvalidDataException("Expected uncompressed 8-bit samples.");
        if (scale == null || tie == null) throw new InvalidDataException("Missing GeoTIFF georeferencing.");

        var codes = new byte[width * height];
        if (tileW > 0)
        {
            int across = (width + tileW - 1) / tileW;
            for (int t = 0; t < offsets.Length; t++)
                for (int r = 0; r < tileH; r++)
                    for (int c = 0; c < tileW; c++)
                    {
                        int x = (t % across) * tileW + c, y = (t / across) * tileH + r;
                        if (x < width && y < height) codes[y * width + x] = b[(int)offsets[t] + r * tileW + c];
                    }
        }
        else
            for (int s = 0; s < offsets.Length; s++)
                for (int k = 0; k < rowsPerStrip * width && s * rowsPerStrip * width + k < codes.Length; k++)
                    codes[s * rowsPerStrip * width + k] = b[(int)offsets[s] + k];

        double west = tie[3], north = tie[4], east = west + scale[0] * width, south = north - scale[1] * height;
        using (var file = File.Create(outPath))
        using (var gz = new GZipStream(file, CompressionLevel.Optimal))
        using (var w = new BinaryWriter(gz))
        {
            w.Write(new char[] { 'S', 'Q', 'C', 'O', 'V', '1' });
            w.Write(width); w.Write(height);
            w.Write(west); w.Write(south); w.Write(east); w.Write(north);
            w.Write(codes);
        }
        int forest = codes.Count(c => c >= 41 && c <= 43), farm = codes.Count(c => c == 81 || c == 82), water = codes.Count(c => c == 11);
        int none = codes.Count(c => c == 0 || c == 250);
        if (none > codes.Length / 2) throw new InvalidDataException("Most of the area has no land cover data (outside the United States?).");
        return string.Format("{0} x {1} cells: {2:0}% forest, {3:0}% pasture and crops, {4:0}% water",
            width, height, 100.0 * forest / codes.Length, 100.0 * farm / codes.Length, 100.0 * water / codes.Length);
    }
}
"@

    $cover = Join-Path $folder "horizon.cover"
    $summary = [CoverConverter]::Convert($tif, $cover)
    Write-Host "$summary -> $cover ($([Math]::Round((Get-Item $cover).Length / 1KB)) KB)"
}
finally {
    Remove-Item $tif -ErrorAction SilentlyContinue
}
