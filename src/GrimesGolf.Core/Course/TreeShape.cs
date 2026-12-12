namespace GrimesGolf.Core.Course;

/// <summary>
/// The shape a tree is drawn in, and so the shape a ball meets: a conifer (tiers of needles narrowing to a point), a
/// broadleaf (a rounded crown high on its trunk) or a palm (a bare trunk under a small crown of fronds at the top).
/// </summary>
public enum TreeForm
{
    Conifer,
    Broadleaf,
    Palm,
}

/// <summary>
/// How a surveyed tree is drawn, shared by the scenery (which builds it) and <see cref="TreeField"/> (which flies balls
/// past it), so a ball is only stopped by a tree where the tree is seen to be. The meshes are one unit tall and
/// <see cref="Width(CourseTree, TreeForm)"/> wide; the numbers here follow them (see <c>TreeFactory</c> and
/// <c>tools/trees/envelope.json</c>).
/// </summary>
public static class TreeShape
{
    /// <summary>How far a crown reaches from the trunk, as a share of the mesh's width.</summary>
    public const double ConiferReach = 0.35, BroadleafReach = 0.43, PalmReach = 0.45;

    /// <summary>Trees are planted this far into the ground (wu), so they never stand on air on a slope.</summary>
    public const double Sunk = 0.3;

    /// <summary>A conifer's tiers start at this share of its height; the tip is at the top.</summary>
    private const double ConiferBottom = 0.16, ConiferTierSpan = 0.66, ConiferTierTop = 0.96;

    /// <summary>A broadleaf crown: an egg around this share of the height, this tall either way.</summary>
    private const double BroadleafMiddle = 0.68, BroadleafHalfHeight = 0.35;

    /// <summary>
    /// A palm's crown: a ball of fronds around this share of the height, this tall either way (shares of the height).
    /// Below it there's only the trunk.
    /// </summary>
    public const double PalmMiddle = 0.82, PalmHalfHeight = 0.2;

    /// <summary>
    /// The biggest tree that can be a palm: no taller than this (wu), and a crown no wider than this (wu, from the
    /// trunk) nor this share of its height. A big broad crown is an oak, wherever it stands.
    /// </summary>
    private const double PalmTallest = 26, PalmWidestCrown = 5.5, PalmSlenderest = 0.36, PalmShortest = 4;

    /// <summary>
    /// Whether a tree is drawn as a conifer: tall, narrow trees mostly are (pines are about 0.15-0.3 wide for their
    /// height, oaks 0.35 and more). Decided from where the tree stands, so every copy of the game (and every run) agrees.
    /// </summary>
    public static bool IsConifer(CourseTree t)
    {
        if (t.Conifer is { } named) return named;
        double slender = t.Crown / Math.Max(t.Height, 0.1);
        double chance = Math.Clamp((0.42 - slender) / 0.22, 0.1, 0.9);
        return Unit(t.At, 0) < chance;
    }

    /// <summary>
    /// Of the trees that could be palms (<see cref="CouldBePalm"/>), the share that are, by region: palms grow wild only
    /// in the warm south. Zero elsewhere. (The desert's fan palms wait for its own tree pack.)
    /// </summary>
    public static double PalmShare(Region region) => region switch
    {
        Region.Lowcountry => 0.45,
        Region.Tropical => 0.55,
        Region.Hawaii => 0.5,
        _ => 0,
    };

    /// <summary>Whether a tree is the size and build of a palm: not too tall, and its crown small and narrow.</summary>
    public static bool CouldBePalm(CourseTree t) =>
        t.Height is >= PalmShortest and <= PalmTallest && t.Crown <= PalmWidestCrown && t.Crown <= t.Height * PalmSlenderest;

    /// <summary>
    /// The shape a tree is drawn in, in a region. Decided from where it stands, its size and the region alone (never
    /// from which models are loaded), so every copy of the game, and every run, plays it the same.
    /// </summary>
    public static TreeForm FormOf(CourseTree t, Region region)
    {
        // A tree the landmarks name is the form of its species, wherever it stands.
        if (t.Species is { } named) return LandmarkSpecies.IsPalm(named) ? TreeForm.Palm : IsConifer(t) ? TreeForm.Conifer : TreeForm.Broadleaf;
        if (CouldBePalm(t) && Unit(t.At, 1) < PalmShare(region)) return TreeForm.Palm;
        return IsConifer(t) ? TreeForm.Conifer : TreeForm.Broadleaf;
    }

    /// <summary>The shape of a tree that's a conifer or not (anywhere palms don't grow).</summary>
    public static TreeForm Form(bool conifer) => conifer ? TreeForm.Conifer : TreeForm.Broadleaf;

    /// <summary>How far a form's crown reaches at its widest, as a share of the mesh's width.</summary>
    public static double Reach(TreeForm form) => form switch
    {
        TreeForm.Conifer => ConiferReach,
        TreeForm.Palm => PalmReach,
        _ => BroadleafReach,
    };

    /// <summary>The mesh's width (wu): what makes its crown reach as far as measured, within sensible proportions.</summary>
    public static double Width(CourseTree t, TreeForm form) => form == TreeForm.Palm
        ? Math.Clamp(t.Crown / PalmReach, t.Height * 0.3, t.Height * 0.9)
        : Math.Clamp(t.Crown / Reach(form), t.Height * 0.45, t.Height * 1.2);

    public static double Width(CourseTree t, bool conifer) => Width(t, Form(conifer));

    /// <summary>
    /// How far the drawn crown reaches from the trunk at <paramref name="up"/> world units above the tree's base (its
    /// ground less <see cref="Sunk"/>); 0 where there is no crown at that height.
    /// </summary>
    public static double CrownRadiusAt(CourseTree t, TreeForm form, double width, double up)
    {
        double y = up / t.Height;   // share of the height
        switch (form)
        {
            case TreeForm.Conifer:
            {
                if (y < ConiferBottom || y > 1) return 0;
                // The tiers' rims, from the widest at the bottom; above the top tier's rim it narrows to the tip.
                double k = Math.Min(1, (y - ConiferBottom) / ConiferTierSpan);
                double rim = 0.33 * Math.Pow(1 - k * 0.92, 0.9) + 0.02;
                if (y > ConiferTierTop) rim *= (1 - y) / (1 - ConiferTierTop);
                return rim * width;
            }
            case TreeForm.Palm:
            {
                double v = (y - PalmMiddle) / PalmHalfHeight;
                return Math.Abs(v) >= 1 ? 0 : PalmReach * width * Math.Sqrt(1 - v * v);
            }
            default:
            {
                double v = (y - BroadleafMiddle) / BroadleafHalfHeight;
                return Math.Abs(v) >= 1 ? 0 : BroadleafReach * width * Math.Sqrt(1 - v * v);
            }
        }
    }

    public static double CrownRadiusAt(CourseTree t, bool conifer, double width, double up) => CrownRadiusAt(t, Form(conifer), width, up);

    /// <summary>Lowest point of the crown (wu above the tree's base): below it there's only the trunk.</summary>
    public static double CrownBottom(CourseTree t, TreeForm form) => t.Height * form switch
    {
        TreeForm.Conifer => ConiferBottom,
        TreeForm.Palm => PalmMiddle - PalmHalfHeight,
        _ => BroadleafMiddle - BroadleafHalfHeight,
    };

    public static double CrownBottom(CourseTree t, bool conifer) => CrownBottom(t, Form(conifer));

    /// <summary>A number in [0, 1) from a point and a salt, the same on every machine (the point is rounded to the hundredth of a world unit).</summary>
    private static double Unit(P2 p, ulong salt)
    {
        ulong h = (ulong)(long)Math.Round(p.X * 100) * 0x9E3779B97F4A7C15UL ^ (ulong)(long)Math.Round(p.Z * 100) * 0xC2B2AE3D27D4EB4FUL;
        // (Salt 0 leaves the hash as it was before palms, so no tree outside their regions changed shape.)
        h ^= salt * 0x165667B19E3779F9UL;
        h ^= h >> 33;
        h *= 0xFF51AFD7ED558CCDUL;
        h ^= h >> 33;
        return (h >> 11) / (double)(1UL << 53);
    }
}
