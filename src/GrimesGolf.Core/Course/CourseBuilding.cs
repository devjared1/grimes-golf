using System.Globalization;
using System.Text.Json;

namespace GrimesGolf.Core.Course;

/// <summary>Where a building's heights came from.</summary>
public enum BuildingHeights
{
    /// <summary>Not known: the game guesses them from the footprint's size.</summary>
    Guessed,
    /// <summary>Measured from the lidar's building returns (class 6) over the footprint.</summary>
    Lidar,
    /// <summary>From OpenStreetMap's <c>height</c> or <c>building:levels</c> tags.</summary>
    Tags,
}

/// <summary>
/// A building in or around the course: a footprint, and how high its walls and roof are where that's known. Scenery
/// only: a ball flies through it, and it's no part of the course's fingerprint.
/// </summary>
/// <param name="Footprint">Its outline on the ground.</param>
/// <param name="Eave">How high its walls are, world units above the ground round it; null if not known.</param>
/// <param name="Top">How high its roof's highest part is, likewise; null if not known.</param>
/// <param name="FoundByLidar">Its footprint is the lidar's, not one OpenStreetMap maps.</param>
public sealed record CourseBuilding(Polygon Footprint, double? Eave = null, double? Top = null, BuildingHeights Heights = BuildingHeights.Guessed,
    bool FoundByLidar = false)
{
    /// <summary>
    /// A roof whose top is within this of its eave is flat (world units). The lidar's flat roofs measure 0.4 wu from
    /// eave to top on the median, its pitched ones 1.3 to 2 (see <c>tools/fetch-buildings.py</c>).
    /// </summary>
    public const double FlatWithin = 1.0;

    /// <summary>Whether its roof is flat (both heights known, the top within <see cref="FlatWithin"/> of the eave).</summary>
    public bool FlatRoof => Eave is { } eave && Top is { } top && top - eave < FlatWithin;
}

/// <summary>
/// The buildings round a course with their heights (<c>buildings.json</c> beside it, made by
/// <c>tools/fetch-buildings.py</c>): footprints from OpenStreetMap, each measured by the lidar where it has building
/// returns in it, and buildings the lidar found that OpenStreetMap doesn't have. A published course carries a copy in
/// its <c>course.json</c> under <see cref="CoursePack.BuildingsKey"/> rather than as a file of its own, which older
/// versions of the app would refuse (see <see cref="CourseStore.Publish"/>).
/// </summary>
public sealed class BuildingSurvey
{
    public const string FileName = "buildings.json";

    /// <summary>The newest format read; a newer file is passed over (the course keeps its mapped buildings, as guessed).</summary>
    public const int Format = 1;

    /// <summary>Further than this from its mapped twin's middle (world units), a building in the file isn't the same one.</summary>
    private const double SameBuilding = 2.0;

    /// <summary>What measured the heights ("USGS 3DEP lidar FL_Peninsular_FDEM_Orange_2018"), or "" where nothing did.</summary>
    public string Lidar { get; }

    /// <summary>A credit the lidar asks for (NOAA's), or "".</summary>
    public string Credit { get; }

    public IReadOnlyList<Entry> Buildings { get; }

    /// <summary>One building as the file has it: its outline as latitudes and longitudes.</summary>
    public sealed record Entry(IReadOnlyList<(double Lat, double Lon)> Outline, double? Eave, double? Top, BuildingHeights Heights, bool FoundByLidar);

    private BuildingSurvey(string lidar, string credit, IReadOnlyList<Entry> buildings) { Lidar = lidar; Credit = credit; Buildings = buildings; }

    /// <summary>
    /// Reads the file's text. A building that can't be read is left out (a course never fails to load over scenery);
    /// throws <see cref="InvalidDataException"/> if it isn't a buildings file at all, or is a newer format than this
    /// version reads.
    /// </summary>
    public static BuildingSurvey Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("buildings", out var list) || list.ValueKind != JsonValueKind.Array)
                throw new InvalidDataException($"{FileName} has no buildings.");
            if (root.TryGetProperty("format", out var f) && f.TryGetInt32(out int format) && format > Format)
                throw new InvalidDataException($"{FileName} is format {format}; this version reads up to {Format}.");
            static string Text(JsonElement e, string key) => e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
            static double? Height(JsonElement e, string key) =>
                e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out double h) && h >= 0 && h < 1000 ? h : null;
            var buildings = new List<Entry>();
            foreach (var b in list.EnumerateArray())
            {
                if (b.ValueKind != JsonValueKind.Object || ParseOutline(Text(b, "outline")) is not { Count: >= 3 } outline) continue;
                double? eave = Height(b, "eave"), top = Height(b, "top");
                if (eave is { } e && top is { } t && t < e) top = e;
                var heights = eave == null && top == null ? BuildingHeights.Guessed : Text(b, "heights") == "tags" ? BuildingHeights.Tags : BuildingHeights.Lidar;
                buildings.Add(new Entry(outline, eave, top, heights, Text(b, "from") == "lidar"));
            }
            return new BuildingSurvey(Text(root, "lidar"), Text(root, "credit"), buildings);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"{FileName} can't be read: {ex.Message}");
        }
    }

    /// <summary>"lat,lon lat,lon ..." as points; null if any can't be read.</summary>
    private static List<(double, double)>? ParseOutline(string text)
    {
        var pts = new List<(double, double)>();
        foreach (var pair in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            int comma = pair.IndexOf(',');
            if (comma <= 0
                || !double.TryParse(pair.AsSpan(0, comma), NumberStyles.Float, CultureInfo.InvariantCulture, out double lat)
                || !double.TryParse(pair.AsSpan(comma + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out double lon)
                || Math.Abs(lat) > 90 || Math.Abs(lon) > 180)
                return null;
            pts.Add((lat, lon));
        }
        return pts;
    }

    /// <summary>
    /// The course's buildings with these in: each mapped building (from its map, <see cref="Course.Buildings"/>) takes
    /// the heights of the one here on its footprint, and the rest are added, those near the course
    /// (<paramref name="near"/>, as the map's are kept) and, for the lidar's own, not on the course's tees, greens,
    /// fairways, bunkers or water (a building there is a mistake: the lidar taking something else for a roof).
    /// </summary>
    public IReadOnlyList<CourseBuilding> Apply(IReadOnlyList<CourseBuilding> mapped, GeoFrame frame, Bounds near, Hole? hole = null, IReadOnlyList<Hole>? holes = null)
    {
        var placed = Buildings.Select(b => (Entry: b, Footprint: new Polygon(b.Outline.Select(p => frame.Point(p.Lat, p.Lon)).ToList()))).ToList();
        var centers = placed.Select(p => p.Footprint.Centroid).ToList();
        var used = new bool[placed.Count];
        var result = new List<CourseBuilding>(mapped.Count + placed.Count);
        foreach (var m in mapped)
        {
            var mid = m.Footprint.Centroid;
            int best = -1;
            double nearest = double.MaxValue;
            for (int i = 0; i < placed.Count; i++)
            {
                if (used[i] || placed[i].Entry.FoundByLidar) continue;
                double d = centers[i].DistanceTo(mid);
                if (d < nearest && (d <= SameBuilding || (m.Footprint.Box.Contains(centers[i]) && m.Footprint.Contains(centers[i])))) { nearest = d; best = i; }
            }
            if (best < 0) { result.Add(m); continue; }
            used[best] = true;
            var e = placed[best].Entry;
            result.Add(e.Heights == BuildingHeights.Guessed ? m : m with { Eave = e.Eave, Top = e.Top, Heights = e.Heights });
        }
        for (int i = 0; i < placed.Count; i++)
        {
            if (used[i]) continue;
            var (e, footprint) = placed[i];
            var box = footprint.Box;
            if (box.Max.X < near.Min.X || box.Min.X > near.Max.X || box.Max.Z < near.Min.Z || box.Min.Z > near.Max.Z) continue;
            // (One the map has already, drawn a little differently: the map's stands.)
            var c = centers[i];
            if (mapped.Any(m => m.Footprint.Box.Contains(c) && m.Footprint.Contains(c))) continue;
            if (e.FoundByLidar && hole != null && hole.LieAt(c) is Lie.Tee or Lie.Green or Lie.Fringe or Lie.Fairway or Lie.Bunker or Lie.Water) continue;
            // (Nor one on a hole's line: a stand or a tent up for a tournament the day of the survey, in front of a tee.)
            if (e.FoundByLidar && holes != null && holes.Any(h => OnLine(footprint, h))) continue;
            result.Add(new CourseBuilding(footprint, e.Eave, e.Top, e.Heights, e.FoundByLidar));
        }
        return result;
    }

    /// <summary>Whether a hole's line (tee to pin, by its corners) runs through a footprint, or within a world unit of it.</summary>
    private static bool OnLine(Polygon footprint, Hole hole)
    {
        var box = footprint.Box.Expand(1);
        var line = hole.Route is { Count: > 1 } route ? route : [hole.Tee, hole.Pin];
        for (int i = 1; i < line.Count; i++)
        {
            P2 a = line[i - 1], d = line[i] - a;
            if (Math.Max(a.X, line[i].X) < box.Min.X || Math.Min(a.X, line[i].X) > box.Max.X || Math.Max(a.Z, line[i].Z) < box.Min.Z || Math.Min(a.Z, line[i].Z) > box.Max.Z) continue;
            int steps = (int)Math.Ceiling(d.Length);
            for (int s = 0; s <= steps; s++)
            {
                var p = a + d * ((double)s / Math.Max(1, steps));
                if (box.Contains(p) && footprint.IsNear(p, 1)) return true;
            }
        }
        return false;
    }
}
