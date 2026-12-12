<#
.SYNOPSIS
  Downloads ground elevation for a golf course from the USGS 3D Elevation Program (3DEP) and saves it compactly.

.DESCRIPTION
  Asks the USGS 3DEP elevation service (best available resolution: about 3 ft from lidar where flown) to export a GeoTIFF of
  just the bounding box, then converts it to the app's .dem format: a gzipped grid of heights in hundredths of a world unit
  (delta-encoded along each row), with the grid's latitude/longitude edges. Rows run north to south.

  3DEP data is public domain (U.S. Geological Survey).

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
    [switch]$Coarse
)
$ErrorActionPreference = "Stop"
# (Windows PowerShell redraws its progress bar for every block it downloads, which slows a big download several times over.)
$ProgressPreference = "SilentlyContinue"

$w, $s, $e, $n = $Bbox.Split(',') | ForEach-Object { [double]::Parse($_, [Globalization.CultureInfo]::InvariantCulture) }
$midLat = ($s + $n) / 2 * [Math]::PI / 180
# 111320 and 110950: world units per degree of longitude (at the equator) and of latitude.
$width = [int][Math]::Ceiling(($e - $w) * 111320 * [Math]::Cos($midLat) / $CellSize)
$height = [int][Math]::Ceiling(($n - $s) * 110950 / $CellSize)
if ($width -gt 8000 -or $height -gt 8000) { throw "Area too large for one request ($width x $height cells); use a smaller box or larger -CellSize." }

$service = "https://elevation.nationalmap.gov/arcgis/rest/services/3DEPElevation/ImageServer/exportImage"
$query = "bbox=$Bbox&bboxSR=4326&imageSR=4326&size=$width,$height&format=tiff&pixelType=F32" +
         "&noDataInterpretation=esriNoDataMatchAny&interpolation=RSP_BilinearInterpolation&f=json"
Write-Host "Requesting $width x $height elevation grid from USGS 3DEP"
$tif = [System.IO.Path]::GetTempFileName()
try {
    # The service often times out on a first request for an area, then manages it.
    foreach ($try in 1..5) {
        try {
            $job = Invoke-RestMethod "$service`?$query" -TimeoutSec 300
            Invoke-WebRequest $job.href -OutFile $tif -UseBasicParsing -TimeoutSec 600
            break
        }
        catch {
            if ($try -eq 5) { throw }
            Write-Host "USGS didn't answer ($($_.Exception.Message)); trying again in 60 s"
            Start-Sleep 60
        }
    }

    Add-Type -Language CSharp -TypeDefinition @"
using System; using System.Collections.Generic; using System.IO; using System.IO.Compression;
public static class DemConverter
{
    // Reads an uncompressed little-endian float32 GeoTIFF (tiled or stripped) in EPSG:4326 and writes the .dem format.
    public static string Convert(string tifPath, string outPath, bool coarse)
    {
        byte[] b = File.ReadAllBytes(tifPath);
        if (b[0] != 'I' || b[1] != 'I') throw new InvalidDataException("Expected a little-endian TIFF.");
        int ifd = BitConverter.ToInt32(b, 4), count = BitConverter.ToUInt16(b, ifd);
        int width = 0, height = 0, bits = 0, compression = 1, format = 1, tileW = 0, tileH = 0, rowsPerStrip = 0;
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
                case 339: format = (int)val(type, at, 0); break;
                case 278: rowsPerStrip = (int)val(type, at, 0); break;
                case 322: tileW = (int)val(type, at, 0); break;
                case 323: tileH = (int)val(type, at, 0); break;
                case 273: case 324: offsets = new uint[n]; for (int k = 0; k < n; k++) offsets[k] = val(type, at, k); break;
                case 33550: scale = new double[n]; for (int k = 0; k < n; k++) scale[k] = BitConverter.ToDouble(b, at + 8 * k); break;
                case 33922: tie = new double[n]; for (int k = 0; k < n; k++) tie[k] = BitConverter.ToDouble(b, at + 8 * k); break;
            }
        }
        if (compression != 1 || bits != 32 || format != 3) throw new InvalidDataException("Expected uncompressed float32 samples.");
        if (scale == null || tie == null) throw new InvalidDataException("Missing GeoTIFF georeferencing.");

        var z = new float[width * height];
        if (tileW > 0)
        {
            int across = (width + tileW - 1) / tileW;
            for (int t = 0; t < offsets.Length; t++)
                for (int r = 0; r < tileH; r++)
                    for (int c = 0; c < tileW; c++)
                    {
                        int x = (t % across) * tileW + c, y = (t / across) * tileH + r;
                        if (x < width && y < height) z[y * width + x] = BitConverter.ToSingle(b, (int)offsets[t] + 4 * (r * tileW + c));
                    }
        }
        else
            for (int s = 0; s < offsets.Length; s++)
                for (int k = 0; k < rowsPerStrip * width && s * rowsPerStrip * width + k < z.Length; k++)
                    z[s * rowsPerStrip * width + k] = BitConverter.ToSingle(b, (int)offsets[s] + 4 * k);

        // No-data is very large/small values. Next to it, along a coast, the service's interpolation blends heights with
        // it, leaving spikes hundreds or thousands of metres high (Newport had 174 cells over 1000 m), so the cells within
        // two of no-data count as no-data too.
        var noData = new bool[z.Length];
        for (int i = 0; i < z.Length; i++) noData[i] = !(z[i] > -500 && z[i] < 9000);
        var drop = (bool[])noData.Clone();
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                if (noData[y * width + x])
                    for (int yy = Math.Max(0, y - 2); yy <= Math.Min(height - 1, y + 2); yy++)
                        for (int xx = Math.Max(0, x - 2); xx <= Math.Min(width - 1, x + 2); xx++) drop[yy * width + xx] = true;
        // A few spikes stand on their own too (Hualalai: 4 cells over 300 m where 99.9% are under 80 m), so a cell 150 m
        // beyond nearly all the rest counts as no-data as well. Real ground is continuous, so it's never that far out.
        var sample = new List<float>();
        for (int i = 0; i < z.Length; i += 7) if (!drop[i]) sample.Add(z[i]);
        sample.Sort();
        if (sample.Count > 0)
        {
            float low = sample[sample.Count / 1000] - 150, high = sample[sample.Count - 1 - sample.Count / 1000] + 150;
            for (int i = 0; i < z.Length; i++) if (z[i] < low || z[i] > high) drop[i] = true;
        }
        // Fill no-data from the left neighbor, then the row above.
        float min = float.MaxValue, max = float.MinValue; int holes = 0;
        for (int i = 0; i < z.Length; i++)
        {
            if (drop[i]) { holes++; z[i] = i % width > 0 ? z[i - 1] : i >= width ? z[i - width] : float.NaN; }
            if (!float.IsNaN(z[i])) { min = Math.Min(min, z[i]); max = Math.Max(max, z[i]); }
        }
        for (int i = 0; i < z.Length; i++) if (float.IsNaN(z[i])) z[i] = min;
        // Heights are stored as 16-bit counts above the lowest: hundredths of a unit reach 650, tenths 6500.
        bool tenths = max - min > 650;
        if (tenths && !coarse) throw new InvalidDataException("Elevation range too large for hundredth-unit storage.");
        if (max - min > 6500) throw new InvalidDataException("Elevation range too large.");
        float step = tenths ? 0.1f : 0.01f;

        double west = tie[3], north = tie[4], east = west + scale[0] * width, south = north - scale[1] * height;
        using (var file = File.Create(outPath))
        using (var gz = new GZipStream(file, CompressionLevel.Optimal))
        using (var w = new BinaryWriter(gz))
        {
            w.Write(new char[] { 'S', 'Q', 'D', 'E', 'M', tenths ? '2' : '1' });
            w.Write(width); w.Write(height);
            w.Write(west); w.Write(south); w.Write(east); w.Write(north);
            w.Write(min);
            if (tenths) w.Write(step);
            for (int y = 0; y < height; y++)
            {
                int prev = 0;
                for (int x = 0; x < width; x++)
                {
                    int hundredths = (int)Math.Round((z[y * width + x] - min) / step);
                    w.Write((short)(hundredths - prev));
                    prev = hundredths;
                }
            }
        }
        return string.Format("{0} x {1} cells, {2:0} to {3:0} ft, {4} no-data cells filled", width, height, min * 3.28084, max * 3.28084, holes);
    }
}
"@

    $full = [System.IO.Path]::GetFullPath($Out)
    New-Item -ItemType Directory -Force -Path (Split-Path $full) | Out-Null
    $summary = [DemConverter]::Convert($tif, $full, [bool]$Coarse)
    Write-Host "$summary -> $full ($([Math]::Round((Get-Item $full).Length / 1MB, 1)) MB)"
}
finally {
    Remove-Item $tif -ErrorAction SilentlyContinue
}
