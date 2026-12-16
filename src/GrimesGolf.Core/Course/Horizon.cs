using System.IO.Compression;

namespace GrimesGolf.Core.Course;

/// <summary>
/// Where a mapped course sits on the earth: the latitude and longitude of its origin and the world units per degree
/// each way (the importer's projection). Scenery uses it to line other geographic data up with the course.
/// </summary>
public readonly record struct GeoFrame(double Lat0, double Lon0, double UnitsPerDegreeLat, double UnitsPerDegreeLon)
{
    public double Lat(P2 p) => Lat0 + p.X / UnitsPerDegreeLat;
    public double Lon(P2 p) => Lon0 + p.Z / UnitsPerDegreeLon;
    public P2 Point(double lat, double lon) => new((lat - Lat0) * UnitsPerDegreeLat, (lon - Lon0) * UnitsPerDegreeLon);
}

/// <summary>What covers the land in one cell of a <see cref="LandCoverGrid"/>, as far as the scenery tells them apart.</summary>
public enum LandCover { Unknown, Water, Developed, Barren, Forest, Evergreen, Shrub, Grass, Pasture, Crops, Wetland, Ice }

/// <summary>
/// Land cover on a latitude/longitude grid, read from the app's .cover format (made by <c>tools/fetch-horizon.ps1</c>
/// from the USGS National Land Cover Database): gzipped, "SQCOV1", width, height, west/south/east/north edges
/// (degrees), then a byte per cell (rows north to south) holding the NLCD class code. Scenery, but for the open
/// water in it (<see cref="Sea"/>, <see cref="SeaSheet"/>): it colors the distant land.
/// <para>
/// Outside the lower 48, and where the national data has gaps, the land comes from sources that must be credited
/// (the Copernicus elevation model, ESA WorldCover). Then the cells are followed by "CREDIT", the credit's length in
/// bytes and its UTF-8 text (<see cref="Credit"/>). Versions of the app from before it stop reading after the cells.
/// After that (or straight after the cells, where there's no credit) may come the coast as a surveyed line
/// (<see cref="Shoreline"/>), which versions from before it don't read either.
/// </para>
/// </summary>
public sealed class LandCoverGrid
{
    private readonly byte[] _codes;

    private LandCoverGrid(int width, int height, double west, double south, double east, double north, byte[] codes, string? credit,
        Shoreline? shoreline = null)
    {
        Width = width; Height = height; West = west; South = south; East = east; North = north;
        _codes = codes;
        Credit = credit;
        Shoreline = shoreline;
    }

    /// <summary>Who to credit for the land around (its heights and cover), if anyone must be; null for public domain data.</summary>
    public string? Credit { get; }

    /// <summary>The coast as a surveyed line, where the course has one; null for most (see <see cref="GrimesGolf.Core.Course.Shoreline"/>).</summary>
    public Shoreline? Shoreline { get; }

    /// <summary>The same cover with this shoreline after its cells (or none).</summary>
    public LandCoverGrid WithShoreline(Shoreline? shoreline) => new(Width, Height, West, South, East, North, _codes, Credit, shoreline);

    public int Width { get; }
    public int Height { get; }
    public double West { get; }
    public double South { get; }
    public double East { get; }
    public double North { get; }

    public static LandCoverGrid Load(Stream stream)
    {
        using var gz = new GZipStream(stream, CompressionMode.Decompress);
        using var r = new BinaryReader(new BufferedStream(gz, 1 << 16));
        if (System.Text.Encoding.ASCII.GetString(r.ReadBytes(6)) != "SQCOV1") throw new InvalidDataException("Not a .cover land cover file.");
        int width = r.ReadInt32(), height = r.ReadInt32();
        double west = r.ReadDouble(), south = r.ReadDouble(), east = r.ReadDouble(), north = r.ReadDouble();
        if (width <= 0 || height <= 0 || (long)width * height > 16_000_000) throw new InvalidDataException("Bad .cover size.");
        if (!(east > west && north > south)) throw new InvalidDataException("Bad .cover edges.");
        var codes = new byte[width * height];
        r.BaseStream.ReadExactly(codes);
        var (credit, shoreline) = ReadAfterCells(r);
        return new LandCoverGrid(width, height, west, south, east, north, codes, credit, shoreline);
    }

    /// <summary>
    /// The credit and the shoreline after the cells, where there are any (a broken one is none: it's never worth failing
    /// over). The credit comes first if there is one.
    /// </summary>
    private static (string? Credit, Shoreline? Shoreline) ReadAfterCells(BinaryReader r)
    {
        string? credit = null;
        try
        {
            var tag = r.ReadBytes(6);
            if (tag.Length == 6 && tag.AsSpan().SequenceEqual("CREDIT"u8))
            {
                int length = r.ReadInt32();
                if (length <= 0 || length > 4096) return (null, null);
                var text = r.ReadBytes(length);
                if (text.Length != length) return (null, null);
                credit = System.Text.Encoding.UTF8.GetString(text);
                tag = r.ReadBytes(6);
            }
            if (tag.Length == 6 && tag.AsSpan().SequenceEqual(Shoreline.Tag)) return (credit, Shoreline.Read(r));
            return (credit, null);
        }
        catch (Exception ex) when (ex is EndOfStreamException or InvalidDataException or IOException)
        {
            return (credit, null);
        }
    }

    /// <summary>Writes the .cover format (tests and tools), with a credit after the cells if one is given.</summary>
    public static void Save(Stream stream, int width, int height, double west, double south, double east, double north, ReadOnlySpan<byte> codes,
        string? credit = null, Shoreline? shoreline = null)
    {
        if (codes.Length != width * height) throw new ArgumentException("One code per cell.", nameof(codes));
        using var gz = new GZipStream(stream, CompressionLevel.Optimal, leaveOpen: true);
        using var w = new BinaryWriter(gz);
        w.Write("SQCOV1"u8);
        w.Write(width); w.Write(height);
        w.Write(west); w.Write(south); w.Write(east); w.Write(north);
        w.Write(codes);
        if (!string.IsNullOrEmpty(credit))
        {
            var text = System.Text.Encoding.UTF8.GetBytes(credit);
            w.Write("CREDIT"u8);
            w.Write(text.Length);
            w.Write(text);
        }
        shoreline?.Write(w);
    }

    /// <summary>Writes this cover in the .cover format, its credit and shoreline included.</summary>
    public void Save(Stream stream) => Save(stream, Width, Height, West, South, East, North, _codes, Credit, Shoreline);

    /// <summary>The cover of the cell holding a point (the nearest cell beyond the edges).</summary>
    public LandCover At(double lat, double lon) => FromNlcd(CodeAt(lat, lon));

    /// <summary>The NLCD class code of the cell holding a point, as stored (it tells deciduous from mixed forest, which <see cref="LandCover"/> doesn't).</summary>
    public int CodeAt(double lat, double lon)
    {
        int x = Math.Clamp((int)((lon - West) / (East - West) * Width), 0, Width - 1);
        int y = Math.Clamp((int)((North - lat) / (North - South) * Height), 0, Height - 1);
        return _codes[y * Width + x];
    }

    /// <summary>Whether a point lies on the grid (cells beyond it would only be its edge's, again).</summary>
    public bool Covers(double lat, double lon) => lat >= South && lat <= North && lon >= West && lon <= East;

    /// <summary>An NLCD class code (11 open water, 41 deciduous forest, 81 pasture and so on) as a <see cref="LandCover"/>.</summary>
    public static LandCover FromNlcd(int code) => code switch
    {
        11 => LandCover.Water,
        // (Glaciers and snow that lasts all year. Versions of the app from before this drew it as water.)
        12 => LandCover.Ice,
        >= 21 and <= 24 => LandCover.Developed,
        31 => LandCover.Barren,
        41 or 43 => LandCover.Forest,
        42 => LandCover.Evergreen,
        51 or 52 => LandCover.Shrub,
        >= 71 and <= 74 => LandCover.Grass,
        81 => LandCover.Pasture,
        82 => LandCover.Crops,
        90 or 95 => LandCover.Wetland,
        _ => LandCover.Unknown,
    };
}

/// <summary>
/// The land around a course, far beyond where a ball can go: coarse heights for several kilometers each way and,
/// if it was fetched, what covers them. Scenery (see <see cref="CoursePack.LoadHorizon"/>), but for the sea it holds:
/// where that is drawn over the course's ground, the ground plays as water (<see cref="SeaSheet"/>, which is in
/// <see cref="CourseFingerprint"/>). Nothing else in it is part of the fingerprint, and physics never reads it.
/// </summary>
public sealed record Horizon(ElevationGrid Heights, LandCoverGrid? Cover);
