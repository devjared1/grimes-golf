using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace GrimesGolf.Core.Course;

/// <summary>
/// Scenery particular to one course that the map doesn't tell: which of its bridges are stone arch bridges, where its
/// beds of azaleas are, trees it is known for, areas planted with something (flowers, a stand of one species, native
/// grass), rings where the survey's trees are taken out, and props. Hand-made (<c>tools/landmarks/&lt;course id&gt;.json</c>,
/// by hand or with the landmark editor) and carried in the course's <c>course.json</c> as <c>landmarks</c>, in latitude
/// and longitude, so it stays put if the course is made again.
/// <para>
/// Most of it is scenery: bridges, flowers, grass and props change nothing about how the hole plays. The trees do:
/// a named tree, a stand and a clear ring change which trees stand (<see cref="Plant"/>), and a ball meets those as it
/// meets surveyed ones. They're carried in the same <c>course.json</c> on every PC, and where a course has any they're
/// part of its <see cref="CourseFingerprint"/>.
/// </para>
/// </summary>
/// <param name="StoneBridges">A mapped bridge within <see cref="BridgeReach"/> of one of these points is a stone arch bridge.</param>
/// <param name="AzaleaBeds">The outlines the azaleas are planted in (only on the rough inside them).</param>
public sealed record CourseLandmarks(IReadOnlyList<P2> StoneBridges, IReadOnlyList<Polygon> AzaleaBeds)
{
    public static readonly CourseLandmarks None = new(Array.Empty<P2>(), Array.Empty<Polygon>());

    /// <summary>How near a bridge one of <see cref="StoneBridges"/> must be to mean it (wu).</summary>
    public const double BridgeReach = 6;

    /// <summary>Named trees, each replacing the surveyed trees inside its crown.</summary>
    public IReadOnlyList<LandmarkTree> Trees { get; init; } = Array.Empty<LandmarkTree>();

    /// <summary>Rings filled with something: flowers, a stand of one species, native grass.</summary>
    public IReadOnlyList<LandmarkArea> Areas { get; init; } = Array.Empty<LandmarkArea>();

    /// <summary>Rings where no surveyed tree stands (where the lidar took a grandstand or a building for trees).</summary>
    public IReadOnlyList<Polygon> Clear { get; init; } = Array.Empty<Polygon>();

    /// <summary>Objects from the shared prop library, each at a place and facing a way (placed by <see cref="LandmarkProps"/>, drawn by <c>PropLibrary</c>).</summary>
    public IReadOnlyList<LandmarkProp> Props { get; init; } = Array.Empty<LandmarkProp>();

    public bool IsEmpty => StoneBridges.Count == 0 && AzaleaBeds.Count == 0 && Trees.Count == 0 && Areas.Count == 0 && Clear.Count == 0 && Props.Count == 0;

    /// <summary>Whether any of it changes which trees stand (and so how the course plays).</summary>
    public bool ChangesTrees => Trees.Count > 0 || Clear.Count > 0 || Areas.Any(a => a.Kind == LandmarkAreaKind.Stand);

    public bool IsStoneBridge(Shape bridge) => StoneBridges.Any(p => bridge.DistanceTo(p) <= BridgeReach);

    // ---- which trees stand -------------------------------------------------------------------------

    /// <summary>Where a stand plants no tree: on anything mown, sanded, wet or paved.</summary>
    private static bool Unplantable(Lie lie) => lie is Lie.Tee or Lie.Fairway or Lie.Fringe or Lie.Green or Lie.Bunker or Lie.Water or Lie.CartPath;

    /// <summary>
    /// The trees that stand once the landmarks are in: the surveyed ones (null = the course wasn't surveyed) less those
    /// in a clear ring or inside a named tree's crown, the named trees, and the stands. A stand with a <c>count</c>
    /// replaces the surveyed trees in its ring with that many of its species, spread through it; without one, the
    /// surveyed trees in its ring become its species, where they stand (and where there are none, it plants about one
    /// for every 90 m²). Stands plant nothing on fairways, greens, tees, bunkers, water or paths (<paramref name="hole"/>:
    /// any hole of the course, for its lies; null plants anywhere in the ring). The same every time.
    /// </summary>
    public IReadOnlyList<CourseTree> Plant(IEnumerable<CourseTree>? surveyed, Hole? hole)
    {
        var survey = surveyed as IReadOnlyList<CourseTree> ?? surveyed?.ToList() ?? (IReadOnlyList<CourseTree>)Array.Empty<CourseTree>();
        if (!ChangesTrees) return survey;
        var named = Trees.Select(t => t.ToTree()).ToList();
        var stands = Areas.Where(a => a.Kind == LandmarkAreaKind.Stand && a.Species is { Length: > 0 }).ToList();
        var kept = new List<CourseTree>(survey.Count);
        foreach (var t in survey)
        {
            if (Clear.Any(ring => ring.Contains(t.At))) continue;
            if (named.Any(n => n.At.DistanceTo(t.At) <= Math.Max(n.Crown, 1.5))) continue;
            var stand = stands.FirstOrDefault(s => s.Ring.Contains(t.At));
            if (stand == null) { kept.Add(t); continue; }
            if (stand.Count != null) continue;   // replaced by the stand's own
            kept.Add(t with { Species = stand.Species, Conifer = LandmarkSpecies.IsConifer(stand.Species!) });
        }
        foreach (var stand in stands)
        {
            int count = stand.Count ?? (survey.Any(t => stand.Ring.Contains(t.At)) ? 0 : (int)Math.Max(1, stand.Ring.Area / 90));
            kept.AddRange(PlantStand(stand, Math.Min(count, 2000), hole, kept.Concat(named).Select(t => t.At).ToList()));
        }
        kept.AddRange(named);
        return kept;
    }

    private static IEnumerable<CourseTree> PlantStand(LandmarkArea stand, int count, Hole? hole, List<P2> taken)
    {
        if (count <= 0) yield break;
        string species = stand.Species!;
        var ring = stand.Ring;
        var box = ring.Box;
        var c = ring.Centroid;
        var rng = new Random(unchecked((int)Math.Round(c.X * 10) * 397 ^ (int)Math.Round(c.Z * 10) ^ species.Length * 7919));
        double spacing = Math.Clamp(Math.Sqrt(ring.Area / count) * 0.55, 1.2, 12);
        double tall = stand.Height ?? LandmarkSpecies.Height(species);
        bool conifer = LandmarkSpecies.IsConifer(species);
        int planted = 0;
        for (int tries = 0; tries < count * 40 && planted < count; tries++)
        {
            var p = new P2(box.Min.X + rng.NextDouble() * (box.Max.X - box.Min.X), box.Min.Z + rng.NextDouble() * (box.Max.Z - box.Min.Z));
            double height = tall * (0.8 + 0.35 * rng.NextDouble());
            double facing = rng.NextDouble() * 360, lean = rng.NextDouble() * (LandmarkSpecies.IsPalm(species) ? 9 : 3);
            if (!ring.Contains(p) || (hole != null && Unplantable(hole.LieAt(p)))) continue;
            if (taken.Any(q => q.DistanceTo(p) < spacing)) continue;
            taken.Add(p);
            planted++;
            yield return new CourseTree(p, height, LandmarkSpecies.Crown(species, height), TreeKind.Group, species, conifer, lean, facing);
        }
    }

    // ---- reading -----------------------------------------------------------------------------------

    /// <summary>
    /// Reads <c>{ "stoneBridges": [[lat, lon], …], "azaleas": [[[lat, lon], …], …], "trees": […], "areas": […],
    /// "clear": [[[lat, lon], …], …], "props": […] }</c> (see <c>docs/regional-scenery-plan.md</c>, 2.1). Anything
    /// that can't be read is left out (a course never fails to load over scenery).
    /// </summary>
    public static CourseLandmarks Parse(string? json, GeoFrame frame)
    {
        if (string.IsNullOrWhiteSpace(json)) return None;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return None;
            P2? Point(JsonElement e) =>
                e.ValueKind == JsonValueKind.Array && e.GetArrayLength() == 2
                && e[0].ValueKind == JsonValueKind.Number && e[1].ValueKind == JsonValueKind.Number
                && e[0].TryGetDouble(out double lat) && e[1].TryGetDouble(out double lon) && Math.Abs(lat) <= 90 && Math.Abs(lon) <= 180 ? frame.Point(lat, lon) : null;
            Polygon? Ring(JsonElement e)
            {
                if (e.ValueKind != JsonValueKind.Array) return null;
                var points = e.EnumerateArray().Select(Point).OfType<P2>().ToList();
                return points.Count >= 3 ? new Polygon(points) : null;
            }
            IEnumerable<JsonElement> List(JsonElement on, string key) =>
                on.TryGetProperty(key, out var list) && list.ValueKind == JsonValueKind.Array ? list.EnumerateArray() : [];
            IEnumerable<JsonElement> Objects(string key) => List(root, key).Where(e => e.ValueKind == JsonValueKind.Object);
            string? Text(JsonElement on, string key) =>
                on.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } s ? s.Trim() : null;
            double? Number(JsonElement on, string key) =>
                on.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out double d) && double.IsFinite(d) ? d : null;
            bool? Flag(JsonElement on, string key) =>
                on.TryGetProperty(key, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : null;
            P2? At(JsonElement on) => on.TryGetProperty("at", out var at) ? Point(at) : null;

            var bridges = List(root, "stoneBridges").Select(Point).OfType<P2>().ToList();
            var beds = List(root, "azaleas").Select(Ring).OfType<Polygon>().ToList();
            var trees = new List<LandmarkTree>();
            foreach (var t in Objects("trees"))
            {
                if (Text(t, "species") is not { } species || At(t) is not { } at) continue;
                double height = Number(t, "height") is > 0.5 and < 150 and var h ? h : LandmarkSpecies.Height(species);
                trees.Add(new LandmarkTree(species.ToLowerInvariant(), at, height,
                    Math.Clamp(Number(t, "lean") ?? 0, 0, 60), Facing(Number(t, "facing")),
                    Number(t, "crown") is > 0.2 and < 60 and var c ? c : null, Flag(t, "conifer")));
            }
            var areas = new List<LandmarkArea>();
            foreach (var a in Objects("areas"))
            {
                if (!a.TryGetProperty("ring", out var r) || Ring(r) is not { } ring) continue;
                string kind = (Text(a, "kind") ?? "").ToLowerInvariant();
                string? flower = Text(a, "flower")?.ToLowerInvariant();
                LandmarkAreaKind? which = kind switch
                {
                    "flowers" or "flower" or "bed" or "beds" => LandmarkAreaKind.Flowers,
                    "azalea" or "azaleas" => LandmarkAreaKind.Flowers,
                    "dogwood" or "dogwoods" => LandmarkAreaKind.Flowers,
                    "stand" => LandmarkAreaKind.Stand,
                    "native-grass" or "native" or "grass" => LandmarkAreaKind.NativeGrass,
                    _ => null,
                };
                if (which == null) continue;
                if (kind.StartsWith("azalea")) flower = "azalea";
                if (kind.StartsWith("dogwood")) flower = "dogwood";
                string? species = Text(a, "species")?.ToLowerInvariant();
                if (which == LandmarkAreaKind.Stand && species == null) continue;
                int? count = Number(a, "count") is > 0 and var n ? (int)Math.Min(n, 5000) : null;
                areas.Add(new LandmarkArea(which.Value, ring)
                {
                    Count = count,
                    Species = which == LandmarkAreaKind.Stand ? species : null,
                    Flower = which == LandmarkAreaKind.Flowers ? flower ?? "bed" : null,
                    Color = Text(a, "color"),
                    Height = Number(a, "height") is > 0.1 and < 150 and var h ? h : null,
                });
            }
            var clear = List(root, "clear").Select(Ring).OfType<Polygon>().ToList();
            var props = new List<LandmarkProp>();
            foreach (var p in Objects("props"))
            {
                if (Text(p, "kind") is not { } kind || At(p) is not { } at) continue;
                props.Add(new LandmarkProp(kind.ToLowerInvariant(), at, Facing(Number(p, "facing")),
                    Number(p, "seats") is >= 0 and var s ? (int)Math.Min(s, 100000) : null, Flag(p, "crowd") ?? false,
                    Text(p, "style")?.ToLowerInvariant(), Number(p, "height") is >= 1 and <= 300 and var ht ? ht : null));
            }
            var marks = new CourseLandmarks(bridges, beds) { Trees = trees, Areas = areas, Clear = clear, Props = props };
            return marks.IsEmpty ? None : marks;
        }
        catch (JsonException)
        {
            return None;
        }
    }

    /// <summary>A bearing in [0, 360).</summary>
    private static double Facing(double? degrees) => degrees is { } d ? ((d % 360) + 360) % 360 : 0;

    // ---- writing -----------------------------------------------------------------------------------

    /// <summary>
    /// These landmarks as the JSON <see cref="Parse"/> reads, in latitude and longitude (to 7 places, a centimeter
    /// or so). Anything else at the top of <paramref name="existing"/> (the file being saved over) is kept as it was.
    /// </summary>
    public string ToJson(GeoFrame frame, string? existing = null)
    {
        JsonObject root;
        try { root = (existing is { Length: > 0 } ? JsonNode.Parse(existing) as JsonObject : null) ?? new JsonObject(); }
        catch (JsonException) { root = new JsonObject(); }
        JsonArray Point(P2 p) => new(Math.Round(frame.Lat(p), 7), Math.Round(frame.Lon(p), 7));
        JsonArray Ring(Polygon ring) => new(ring.Points.Select(p => (JsonNode)Point(p)).ToArray());
        static double R(double v, int places = 2) => Math.Round(v, places);
        void Set(string key, IEnumerable<JsonNode> items)
        {
            var list = items.ToArray();
            if (list.Length == 0) root.Remove(key);
            else root[key] = new JsonArray(list);
        }

        Set("stoneBridges", StoneBridges.Select(p => (JsonNode)Point(p)));
        Set("azaleas", AzaleaBeds.Select(b => (JsonNode)Ring(b)));
        Set("trees", Trees.Select(t =>
        {
            var o = new JsonObject { ["species"] = t.Species, ["at"] = Point(t.At), ["height"] = R(t.Height, 1) };
            if (t.Lean != 0) o["lean"] = R(t.Lean, 1);
            if (t.Facing != 0) o["facing"] = R(t.Facing, 0);
            if (t.Crown is { } c) o["crown"] = R(c, 1);
            if (t.Conifer is { } k) o["conifer"] = k;
            return (JsonNode)o;
        }));
        Set("areas", Areas.Select(a =>
        {
            var o = new JsonObject { ["kind"] = a.Kind switch { LandmarkAreaKind.Stand => "stand", LandmarkAreaKind.NativeGrass => "native-grass", _ => "flowers" } };
            if (a.Flower != null) o["flower"] = a.Flower;
            if (a.Species != null) o["species"] = a.Species;
            if (a.Color != null) o["color"] = a.Color;
            if (a.Height is { } h) o["height"] = R(h, 1);
            if (a.Count is { } n) o["count"] = n;
            o["ring"] = Ring(a.Ring);
            return (JsonNode)o;
        }));
        Set("clear", Clear.Select(r => (JsonNode)Ring(r)));
        Set("props", Props.Select(p =>
        {
            var o = new JsonObject { ["kind"] = p.Kind, ["at"] = Point(p.At), ["facing"] = R(p.Facing, 0) };
            if (p.Seats is { } s) o["seats"] = s;
            if (p.Crowd) o["crowd"] = true;
            if (p.Style != null) o["style"] = p.Style;
            if (p.Height is { } ht) o["height"] = R(ht, 1);
            return (JsonNode)o;
        }));
        return Compact(root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    }

    /// <summary>Puts each <c>[lat, lon]</c> pair on one line, as the hand-written files have them.</summary>
    private static string Compact(string json) =>
        System.Text.RegularExpressions.Regex.Replace(json, @"\[\s*(-?[0-9.Ee+-]+),\s*(-?[0-9.Ee+-]+)\s*\]", "[$1, $2]");
}

/// <summary>
/// A tree a course is known for (the lone cypress): of a named species (its id in the tree packs, "monterey-cypress"),
/// standing at a place, this tall (wu), leaning <paramref name="Lean"/> degrees toward <paramref name="Facing"/> (a
/// compass bearing). <paramref name="Crown"/> (radius, wu) and <paramref name="Conifer"/> say how it's drawn and played;
/// without them they come from the species (<see cref="LandmarkSpecies"/>).
/// </summary>
public sealed record LandmarkTree(string Species, P2 At, double Height, double Lean = 0, double Facing = 0, double? Crown = null, bool? Conifer = null)
{
    public double CrownRadius => Crown ?? LandmarkSpecies.Crown(Species, Height);

    public CourseTree ToTree() =>
        new(At, Height, CrownRadius, TreeKind.Single, Species, Conifer ?? LandmarkSpecies.IsConifer(Species), Lean, Facing);
}

public enum LandmarkAreaKind { Flowers, Stand, NativeGrass }

/// <summary>
/// A ring filled with something. <see cref="LandmarkAreaKind.Flowers"/>: <see cref="Flower"/> says which ("azalea",
/// "dogwood", or "bed" of low flowers in <see cref="Color"/>, a name or <c>#rrggbb</c>). <see cref="LandmarkAreaKind.Stand"/>:
/// trees of one <see cref="Species"/>, whatever the region grows (see <see cref="CourseLandmarks.Plant"/>), about
/// <see cref="Height"/> tall. <see cref="LandmarkAreaKind.NativeGrass"/>: tall unmown grass. <see cref="Count"/>: how
/// many plants or trees (null = as many as fill it).
/// </summary>
public sealed record LandmarkArea(LandmarkAreaKind Kind, Polygon Ring)
{
    public int? Count { get; init; }
    public string? Species { get; init; }
    public string? Flower { get; init; }
    public string? Color { get; init; }
    public double? Height { get; init; }
}

/// <summary>
/// An object from the shared prop library (<paramref name="Kind"/>: "grandstand", "tent", "leaderboard"…) standing at
/// a place, facing a compass bearing (degrees). <paramref name="Seats"/> for a grandstand; <paramref name="Crowd"/>: people
/// in it, who react to shots. <paramref name="Style"/>: a look the kind comes in where it has more than one (a
/// lighthouse is banded red and white, or "white"); null, or one the kind doesn't know, is its usual look. No real
/// names, logos or signs (docs/regional-scenery-plan.md, open question 3). <paramref name="Height"/>: how tall it stands,
/// base to top (wu), for a lighthouse (the real one's published height); null, and every other kind, is the library's
/// usual size. Versions of the app from before it ignore it and build the usual 18 m tower.
/// </summary>
public sealed record LandmarkProp(string Kind, P2 At, double Facing = 0, int? Seats = null, bool Crowd = false, string? Style = null, double? Height = null);

/// <summary>
/// What a landmark needs to know about a species by its name alone, before (or without) its pack being loaded: whether
/// it plays as a conifer, and how tall and wide it grows when the landmark doesn't say. The names are the tree packs'
/// (<c>tools/trees/species/&lt;pack&gt;/&lt;species&gt;.json</c>).
/// </summary>
public static class LandmarkSpecies
{
    private static readonly string[] Needles = ["pine", "cypress", "cedar", "spruce", "fir", "hemlock", "redwood", "tamarack", "juniper", "larch", "sequoia"];

    public static bool IsPalm(string species) => species.Contains("palm", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether it plays as a column (<see cref="TreeForm.Column"/>): a saguaro or a Joshua tree.</summary>
    public static bool IsColumn(string species) =>
        species.Equals("saguaro", StringComparison.OrdinalIgnoreCase) || species.Equals("joshua-tree", StringComparison.OrdinalIgnoreCase);

    public static bool IsConifer(string species) =>
        !IsPalm(species) && Needles.Any(n => species.Contains(n, StringComparison.OrdinalIgnoreCase));

    /// <summary>A typical grown height (m = wu).</summary>
    public static double Height(string species)
    {
        string s = species.ToLowerInvariant();
        return s switch
        {
            "monterey-cypress" => 11,
            "bald-cypress" => 24,
            "dogwood" or "flowering-dogwood" => 6,
            "wax-myrtle" => 5,
            "saguaro" => 9,
            "joshua-tree" or "ocotillo" => 5,
            "sabal-palmetto" => 11,
            "redwood" => 45,
            _ when s.Contains("palm") => 13,
            _ when s.Contains("pine") => 24,
            _ when s.Contains("spruce") || s.Contains("fir") || s.Contains("hemlock") => 24,
            _ when s.Contains("cedar") || s.Contains("juniper") => 12,
            _ when s.Contains("oak") => 18,
            _ when s.Contains("magnolia") => 15,
            _ => 15,
        };
    }

    /// <summary>How far the crown reaches from the trunk (wu) on a tree this tall.</summary>
    public static double Crown(string species, double height)
    {
        string s = species.ToLowerInvariant();
        double share = s switch
        {
            "monterey-cypress" => 0.55,   // wind-shaped: flat-topped and wider than it's tall
            "live-oak" or "coast-live-oak" => 0.6,
            _ when IsPalm(s) => 0.24,
            _ when IsColumn(s) => 0.2,
            _ when IsConifer(s) => 0.2,
            _ => 0.36,
        };
        return Math.Max(0.5, height * share);
    }
}
