using System.Text.Json;

namespace GrimesGolf.Core.Course;

/// <summary>One model of a species: a tree of a given build (<see cref="Aspect"/> = mesh width over height).</summary>
public sealed record TreeVariant(string Id, double Aspect);

/// <summary>
/// A kind of tree the scenery has models for. Colors are linear red, green, blue. <see cref="Form"/> is the shape it
/// plays as (its models sit inside that <see cref="TreeShape"/>); <see cref="Stands"/> marks species that grow in
/// stands of their own (pines); <see cref="Share"/> is how common it is among its form. <see cref="Tallest"/> is the
/// tallest it grows (wu), if that's less than any tree surveyed: a taller tree is drawn as another species.
/// </summary>
public sealed record TreeSpecies(
    string Id, string Name, TreeForm Form, bool Stands, double Share,
    float[] LeafColor, float[] LeafMean, float[] BarkColor, string Bark, double BarkTile,
    IReadOnlyList<TreeVariant> Variants, double? Tallest = null)
{
    public bool Conifer => Form == TreeForm.Conifer;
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
    /// broadleaf (a palm): versions of the game that read only 1 would draw it as a broadleaf, so they're kept from
    /// reading it at all and draw the first pack instead. A list with only those two forms is still written as 1.
    /// </summary>
    public const int Format = 2;

    /// <summary>Side of the squares (wu) within which most trees of a kind are one species, as woods grow.</summary>
    private const double StandSize = 70;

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
                    _ => null,
                };
                if (form == null) continue;   // (a form from a newer version: its models fit no shape this one knows)
                double? tallest = s.TryGetProperty("tallest", out var t) && t.ValueKind == JsonValueKind.Number && t.GetDouble() > 0 ? t.GetDouble() : null;
                species.Add(new TreeSpecies(
                    s.GetProperty("id").GetString()!, s.GetProperty("name").GetString()!,
                    form.Value, s.GetProperty("stands").GetBoolean(),
                    Math.Max(s.GetProperty("share").GetDouble(), 0.01),
                    Floats(s.GetProperty("leafColor")), Floats(s.GetProperty("leafMean")), Floats(s.GetProperty("barkColor")),
                    s.GetProperty("bark").GetString()!, s.GetProperty("barkTile").GetDouble(), variants, tallest));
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

    private static float[] Floats(JsonElement e) => e.EnumerateArray().Select(v => v.GetSingle()).ToArray();

    /// <summary>Whether there's a model for this form of tree at all.</summary>
    public bool Has(TreeForm form) => Species.Any(s => s.Form == form);

    public bool Has(bool conifer) => Has(TreeShape.Form(conifer));

    /// <summary>
    /// The model for a tree standing at (<paramref name="x"/>, <paramref name="z"/>) (wu): indexes into
    /// <see cref="Species"/> and its variants, or null when there's no model of its form. The same for a spot every
    /// time. Neighbors are mostly one species (more so for species that grow in stands); a species is passed over for
    /// a tree taller than it grows (<paramref name="height"/>, wu; 0 = any), unless every one of its form would be;
    /// the variant is the one built most like the tree (<paramref name="aspect"/> = its mesh width over its height),
    /// so it's stretched least.
    /// </summary>
    public (int Species, int Variant)? Choose(double x, double z, TreeForm form, double aspect, double height = 0)
    {
        if (!Has(form)) return null;
        ulong stand = Hash((long)Math.Floor(x / StandSize), (long)Math.Floor(z / StandSize), form switch { TreeForm.Conifer => 11UL, TreeForm.Broadleaf => 12UL, _ => 15UL });
        ulong own = Hash((long)Math.Round(x * 100), (long)Math.Round(z * 100), 13);
        // Most trees take their stand's species; the rest are whatever seeded in.
        bool withStand = Unit(own) < 0.7;
        bool fits = Species.Any(s => s.Form == form && Grows(s, height));
        int species = Pick(form, fits ? height : 0, Unit(withStand ? stand : Hash((long)own, 5, 14)), favorStands: withStand);
        var variants = Species[species].Variants;
        int best = 0;
        for (int i = 1; i < variants.Count; i++)
            if (Math.Abs(Math.Log(variants[i].Aspect / aspect)) < Math.Abs(Math.Log(variants[best].Aspect / aspect))) best = i;
        return (species, best);
    }

    public (int Species, int Variant)? Choose(double x, double z, bool conifer, double aspect) => Choose(x, z, TreeShape.Form(conifer), aspect);

    /// <summary>Whether a species grows as tall as this (wu; 0 = any height).</summary>
    private static bool Grows(TreeSpecies s, double height) => height <= 0 || s.Tallest is not { } tallest || height <= tallest;

    private int Pick(TreeForm form, double height, double unit, bool favorStands)
    {
        double Weight(TreeSpecies s) => s.Form != form || !Grows(s, height) ? 0 : s.Share * (favorStands && s.Stands ? 3 : 1);
        double at = unit * Species.Sum(Weight);
        int last = 0;
        for (int i = 0; i < Species.Count; i++)
        {
            double w = Weight(Species[i]);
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
