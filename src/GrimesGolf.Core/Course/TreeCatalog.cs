using System.Text.Json;

namespace GrimesGolf.Core.Course;

/// <summary>One model of a species: a tree of a given build (<see cref="Aspect"/> = mesh width over height).</summary>
public sealed record TreeVariant(string Id, double Aspect);

/// <summary>
/// A kind of tree the scenery has models for. Colors are linear red, green, blue. <see cref="Form"/> is the shape it
/// plays as (its models sit inside that <see cref="TreeShape"/>); <see cref="Stands"/> marks species that grow in
/// stands of their own (pines); <see cref="Share"/> is how common it is among its form. <see cref="MaxHeight"/> is as
/// tall as it grows (wu; unlimited where the list doesn't say), and <see cref="Wet"/> marks the species of wet ground
/// (cottonwood by a mountain stream). <see cref="Ranges"/> is where in the pack's part of the world it grows (null: all of it).
/// </summary>
public sealed record TreeSpecies(
    string Id, string Name, TreeForm Form, bool Stands, double Share,
    float[] LeafColor, float[] LeafMean, float[] BarkColor, string Bark, double BarkTile,
    IReadOnlyList<TreeVariant> Variants, double MaxHeight = double.PositiveInfinity, bool Wet = false,
    IReadOnlyList<GeoBox>? Ranges = null)
{
    public bool Conifer => Form == TreeForm.Conifer;

    /// <summary>Whether it grows at a place (latitude and longitude, degrees; null = nobody knows where, and it does).</summary>
    public bool GrowsAt((double Lat, double Lon)? place) => Ranges == null || place is not { } at || Ranges.Any(r => r.Holds(at.Lat, at.Lon));
}

/// <summary>A box of latitude and longitude (degrees; west and south are negative).</summary>
public readonly record struct GeoBox(double South, double West, double North, double East)
{
    public bool Holds(double lat, double lon) => lat >= South && lat <= North && lon >= West && lon <= East;
}

/// <summary>
/// The tree models made by <c>tools/trees</c> (its <c>trees.json</c>), and which of them stands where. Scenery only:
/// every model sits inside its kind's <see cref="TreeShape"/>, so which one is drawn changes nothing about how a
/// ball flies past, and nothing here is part of a course's <see cref="CourseFingerprint"/>.
/// </summary>
public sealed class TreeCatalog
{
    /// <summary>
    /// The newest <c>format</c> this reader understands. 2 is a list with a species of a form other than conifer and
    /// broadleaf (a palm, a column): versions of the game that read only 1 would draw it as a broadleaf, so they're kept
    /// from reading it at all and draw the first pack instead. A list with only those two forms is still written as 1.
    /// (A version that reads 2 but doesn't know a form leaves that species out.)
    /// </summary>
    public const int Format = 2;

    /// <summary>Side of the squares (wu) within which most trees of a kind are one species, as woods grow.</summary>
    private const double StandSize = 70;

    /// <summary>How many of the trees on wet ground are the wet ground's species, where the pack has one.</summary>
    private const double WetShare = 0.75;

    public IReadOnlyList<TreeSpecies> Species { get; }

    /// <summary>
    /// The far-off pictures of each model: <see cref="Frames"/> x <see cref="Frames"/> views, each showing
    /// <see cref="Span"/> of the unit mesh's space around <see cref="Center"/>.
    /// </summary>
    public int Frames { get; }
    public double Span { get; }
    public (double X, double Y, double Z) Center { get; }

    private TreeCatalog(IReadOnlyList<TreeSpecies> species, int frames, double span, (double, double, double) center) =>
        (Species, Frames, Span, Center) = (species, frames, span, center);

    /// <summary>Reads a <c>trees.json</c>; null if it isn't one this version understands or it lists no usable species.</summary>
    public static TreeCatalog? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            int format = root.GetProperty("format").GetInt32();
            if (format < 1 || format > Format) return null;
            var imp = root.GetProperty("impostor");
            var center = Floats(imp.GetProperty("center"));
            var species = new List<TreeSpecies>();
            foreach (var s in root.GetProperty("species").EnumerateArray())
            {
                var variants = s.GetProperty("variants").EnumerateArray()
                    .Select(v => new TreeVariant(v.GetProperty("id").GetString()!, v.GetProperty("aspect").GetDouble()))
                    .Where(v => v.Aspect > 0).ToList();
                if (variants.Count == 0) continue;
                TreeForm? form = s.GetProperty("kind").GetString() switch
                {
                    "conifer" => TreeForm.Conifer,
                    "broadleaf" => TreeForm.Broadleaf,
                    "palm" => TreeForm.Palm,
                    "column" => TreeForm.Column,
                    _ => null,
                };
                if (form == null) continue;   // (a form from a newer version: its models fit no shape this one knows)
                double? tallest = s.TryGetProperty("tallest", out var t) && t.ValueKind == JsonValueKind.Number && t.GetDouble() > 0 ? t.GetDouble() : null;
                species.Add(new TreeSpecies(
                    s.GetProperty("id").GetString()!, s.GetProperty("name").GetString()!,
                    form.Value, s.GetProperty("stands").GetBoolean(),
                    Math.Max(s.GetProperty("share").GetDouble(), 0.01),
                    Floats(s.GetProperty("leafColor")), Floats(s.GetProperty("leafMean")), Floats(s.GetProperty("barkColor")),
                    s.GetProperty("bark").GetString()!, s.GetProperty("barkTile").GetDouble(), variants,
                    // ("tallest" is what the first packs with palms call it.)
                    s.TryGetProperty("maxHeight", out var tall) && tall.GetDouble() > 0 ? tall.GetDouble() : tallest ?? double.PositiveInfinity,
                    s.TryGetProperty("wet", out var wet) && wet.GetBoolean(),
                    s.TryGetProperty("ranges", out var ranges) ? ranges.EnumerateArray().Select(Box).ToList() : null));
            }
            int frames = imp.GetProperty("frames").GetInt32();
            double span = imp.GetProperty("span").GetDouble();
            if (species.Count == 0 || frames < 1 || span <= 0 || center.Length != 3) return null;
            return new TreeCatalog(species, frames, span, (center[0], center[1], center[2]));
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    /// <summary>A range as the list writes it: south, west, north, east.</summary>
    private static GeoBox Box(JsonElement e) => e.GetArrayLength() == 4 ? new(e[0].GetDouble(), e[1].GetDouble(), e[2].GetDouble(), e[3].GetDouble())
        : throw new FormatException("A range is south, west, north, east.");

    private static float[] Floats(JsonElement e) => e.EnumerateArray().Select(v => v.GetSingle()).ToArray();

    /// <summary>Whether there's a model for this form of tree at all.</summary>
    public bool Has(TreeForm form) => Species.Any(s => s.Form == form);

    public bool Has(bool conifer) => Has(TreeShape.Form(conifer));

    /// <summary>
    /// The model for a tree standing at (<paramref name="x"/>, <paramref name="z"/>) (wu): indexes into
    /// <see cref="Species"/> and its variants, or null when there's no model of its form. The same for a spot every
    /// time. Neighbors are mostly one species (more so for species that grow in stands); the variant is the one built
    /// most like the tree (<paramref name="aspect"/> = its mesh width over its height), so it's stretched least.
    /// No species is chosen for a tree taller than it grows (<paramref name="height"/>, wu; where none of its form
    /// grows that tall, the tallest-growing one is), and most trees on <paramref name="wet"/> ground are the wet
    /// ground's species, where there is one of their form. Only species that grow at the course's
    /// <paramref name="place"/> (latitude and longitude) are chosen, unless none of the form does.
    /// </summary>
    public (int Species, int Variant)? Choose(double x, double z, TreeForm form, double aspect, double height = 0, bool wet = false, (double Lat, double Lon)? place = null)
    {
        if (!Has(form)) return null;
        var here = Species.Select(s => s.Form == form && s.GrowsAt(place)).ToArray();
        if (!here.Contains(true)) here = Species.Select(s => s.Form == form).ToArray();
        var fits = Species.Select((s, i) => here[i] && s.MaxHeight >= height).ToArray();
        if (!fits.Contains(true))
        {
            int tallest = -1;
            for (int i = 0; i < Species.Count; i++)
                if (here[i] && (tallest < 0 || Species[i].MaxHeight > Species[tallest].MaxHeight)) tallest = i;
            fits[tallest] = true;
        }
        ulong stand = Hash((long)Math.Floor(x / StandSize), (long)Math.Floor(z / StandSize), form switch { TreeForm.Conifer => 11UL, TreeForm.Broadleaf => 12UL, TreeForm.Column => 16UL, _ => 15UL });
        ulong own = Hash((long)Math.Round(x * 100), (long)Math.Round(z * 100), 13);
        // Most trees take their stand's species; the rest are whatever seeded in.
        bool withStand = Unit(own) < 0.7;
        int species;
        if (wet && Enumerable.Range(0, Species.Count).Any(i => fits[i] && Species[i].Wet) && Unit(Hash((long)own, 7, 15)) < WetShare)
            species = Pick(i => fits[i] && Species[i].Wet, Unit(stand), favorStands: false);
        else
            species = Pick(i => fits[i], Unit(withStand ? stand : Hash((long)own, 5, 14)), favorStands: withStand);
        var variants = Species[species].Variants;
        int best = 0;
        for (int i = 1; i < variants.Count; i++)
            if (Math.Abs(Math.Log(variants[i].Aspect / aspect)) < Math.Abs(Math.Log(variants[best].Aspect / aspect))) best = i;
        return (species, best);
    }

    public (int Species, int Variant)? Choose(double x, double z, bool conifer, double aspect, double height = 0, bool wet = false) =>
        Choose(x, z, TreeShape.Form(conifer), aspect, height, wet);

    private int Pick(Func<int, bool> allowed, double unit, bool favorStands)
    {
        double Weight(int i) => !allowed(i) ? 0 : Species[i].Share * (favorStands && Species[i].Stands ? 3 : 1);
        double at = unit * Enumerable.Range(0, Species.Count).Sum(Weight);
        int last = 0;
        for (int i = 0; i < Species.Count; i++)
        {
            double w = Weight(i);
            if (w <= 0) continue;
            last = i;
            if (at < w) return i;
            at -= w;
        }
        return last;
    }

    private static ulong Hash(long a, long b, ulong salt)
    {
        ulong h = (ulong)a * 0x9E3779B97F4A7C15UL ^ (ulong)b * 0xC2B2AE3D27D4EB4FUL ^ salt * 0x165667B19E3779F9UL;
        h ^= h >> 33;
        h *= 0xFF51AFD7ED558CCDUL;
        h ^= h >> 33;
        h *= 0xC4CEB9FE1A85EC53UL;
        h ^= h >> 33;
        return h;
    }

    private static double Unit(ulong h) => (h >> 11) / (double)(1UL << 53);
}
