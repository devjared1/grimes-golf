namespace GrimesGolf.Core.Course;

/// <summary>
/// The shape a tree is drawn in, and so the shape a ball meets: a conifer (tiers of needles narrowing to a point), a
/// broadleaf (a rounded crown high on its trunk), a palm (a bare trunk under a small crown of fronds at the top) or a
/// column (a saguaro or a Joshua tree: a solid stem to the top, with arms standing round it above its foot).
/// </summary>
public enum TreeForm
{
    Conifer,
    Broadleaf,
    Palm,
    Column,
}

/// <summary>The forms of tree a region can have that not every place in it does (<see cref="TreeShape.LackingAt"/>).</summary>
[Flags]
public enum TreeForms { None = 0, Palm = 1, Column = 2 }

/// <summary>
/// How a surveyed tree is drawn, shared by the scenery (which builds it) and <see cref="TreeField"/> (which flies balls
/// past it), so a ball is only stopped by a tree where the tree is seen to be. The meshes are one unit tall and
/// <see cref="Width(CourseTree, TreeForm)"/> wide; the numbers here follow them (see <c>TreeFactory</c> and
/// <c>tools/trees/envelope.json</c>).
/// </summary>
public static class TreeShape
{
    /// <summary>How far a crown reaches from the trunk, as a share of the mesh's width.</summary>
    public const double ConiferReach = 0.35, BroadleafReach = 0.43, PalmReach = 0.45, ColumnReach = 0.42;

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
    /// A column's arms stand round its stem from this share of its height to the top (a cylinder <see cref="ColumnReach"/>
    /// of the mesh's width from the stem); below it there's only the stem. The stem itself is solid all the way up.
    /// </summary>
    public const double ColumnBottom = 0.22;

    /// <summary>
    /// The trees that can be columns: this tall (wu), and a crown no wider than this (wu, from the stem) nor this share
    /// of the height. A saguaro is 3 to 15 m with its arms close in; anything broader is a mesquite or a palo verde.
    /// </summary>
    private const double ColumnShortest = 3, ColumnTallest = 15, ColumnWidestCrown = 3, ColumnSlenderest = 0.4;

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
    /// in the warm south, and in the desert where courses plant fan palms. Zero elsewhere.
    /// </summary>
    public static double PalmShare(Region region) => region switch
    {
        Region.Lowcountry => 0.45,
        Region.Tropical => 0.55,
        Region.Hawaii => 0.5,
        Region.Desert => 0.3,
        _ => 0,
    };

    /// <summary>
    /// Of the trees that could be columns (<see cref="CouldBeColumn"/>) and aren't palms, the share that are, by region:
    /// saguaros and Joshua trees grow only in the desert.
    /// </summary>
    public static double ColumnShare(Region region) => region == Region.Desert ? 0.35 : 0;

    /// <summary>
    /// The forms a region's trees can take that don't grow at a place in it (latitude and longitude, degrees). The
    /// desert's columns are saguaros (the Sonoran Desert: southern Arizona) and Joshua trees (the Mojave: around Las
    /// Vegas and into the corner of Utah), and there are none in New Mexico, west Texas or the Great Basin. Its planted
    /// palms don't stand the winters of the high country round Santa Fe, or of the north. Rough boxes: the same ones
    /// give the species their ranges in <c>tools/trees/species/trees-desert</c> (<see cref="TreeSpecies.Ranges"/>).
    /// </summary>
    public static TreeForms LackingAt(Region region, double lat, double lon)
    {
        if (region != Region.Desert) return TreeForms.None;
        bool columns = Saguaros.Holds(lat, lon) || JoshuaTrees.Holds(lat, lon);
        bool cold = lat > 37.5 || (lat > 33.5 && lon > -111);
        return (columns ? TreeForms.None : TreeForms.Column) | (cold ? TreeForms.Palm : TreeForms.None);
    }

    /// <summary>Where saguaros and Joshua trees grow.</summary>
    public static readonly GeoBox Saguaros = new(26, -115.2, 35, -109.6), JoshuaTrees = new(34.2, -118.7, 37.5, -113.2);

    /// <summary>
    /// In the desert a tree shorter than this (wu) that its survey doesn't say is a conifer isn't one: the desert's own
    /// small trees are mesquite, palo verde and ocotillo, and its conifers are the tall pines courses plant.
    /// </summary>
    private const double DesertConiferShortest = 9;

    /// <summary>Whether a tree is the size and build of a saguaro or a Joshua tree: not too tall, its arms close in.</summary>
    public static bool CouldBeColumn(CourseTree t) =>
        t.Height is >= ColumnShortest and <= ColumnTallest && t.Crown <= ColumnWidestCrown && t.Crown <= t.Height * ColumnSlenderest;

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
        if (t.Species is { } named)
            return LandmarkSpecies.IsPalm(named) ? TreeForm.Palm : LandmarkSpecies.IsColumn(named) ? TreeForm.Column : IsConifer(t) ? TreeForm.Conifer : TreeForm.Broadleaf;
        if (t.Understory) return TreeForm.Palm;
        if (!t.Lacks.HasFlag(TreeForms.Palm) && CouldBePalm(t) && Unit(t.At, 1) < PalmShare(region)) return TreeForm.Palm;
        // (Its own salt, so which trees are palms didn't change when columns came.)
        if (!t.Lacks.HasFlag(TreeForms.Column) && CouldBeColumn(t) && Unit(t.At, 2) < ColumnShare(region)) return TreeForm.Column;
        if (region == Region.Desert && t.Conifer == null && t.Height < DesertConiferShortest) return TreeForm.Broadleaf;
        return IsConifer(t) ? TreeForm.Conifer : TreeForm.Broadleaf;
    }

    /// <summary>The shape of a tree that's a conifer or not (anywhere palms don't grow).</summary>
    public static TreeForm Form(bool conifer) => conifer ? TreeForm.Conifer : TreeForm.Broadleaf;

    /// <summary>How far a form's crown reaches at its widest, as a share of the mesh's width.</summary>
    public static double Reach(TreeForm form) => form switch
    {
        TreeForm.Conifer => ConiferReach,
        TreeForm.Palm => PalmReach,
        TreeForm.Column => ColumnReach,
        _ => BroadleafReach,
    };

    /// <summary>The mesh's width (wu): what makes its crown reach as far as measured, within sensible proportions.</summary>
    public static double Width(CourseTree t, TreeForm form) => form switch
    {
        TreeForm.Palm => Math.Clamp(t.Crown / PalmReach, t.Height * 0.3, t.Height * 0.9),
        TreeForm.Column => Math.Clamp(t.Crown / ColumnReach, t.Height * 0.25, t.Height * 0.8),
        _ => Math.Clamp(t.Crown / Reach(form), t.Height * 0.45, t.Height * 1.2),
    };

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
            case TreeForm.Column:
                return y < ColumnBottom || y > 1 ? 0 : ColumnReach * width;
            default:
            {
                double v = (y - BroadleafMiddle) / BroadleafHalfHeight;
                return Math.Abs(v) >= 1 ? 0 : BroadleafReach * width * Math.Sqrt(1 - v * v);
            }
        }
    }

    public static double CrownRadiusAt(CourseTree t, bool conifer, double width, double up) => CrownRadiusAt(t, Form(conifer), width, up);

    /// <summary>
    /// The radius of a tree's trunk (wu), which stops whatever reaches it: below its crown, and for a column (whose stem
    /// is solid) all the way up.
    /// </summary>
    public static double TrunkRadius(CourseTree t, TreeForm form) => form == TreeForm.Column
        ? Math.Clamp(t.Height * 0.03, 0.15, 0.45)
        : Math.Clamp(t.Height * 0.015, 0.08, 0.4);

    /// <summary>Lowest point of the crown (wu above the tree's base): below it there's only the trunk.</summary>
    public static double CrownBottom(CourseTree t, TreeForm form) => t.Height * form switch
    {
        TreeForm.Conifer => ConiferBottom,
        TreeForm.Palm => PalmMiddle - PalmHalfHeight,
        TreeForm.Column => ColumnBottom,
        _ => BroadleafMiddle - BroadleafHalfHeight,
    };

    public static double CrownBottom(CourseTree t, bool conifer) => CrownBottom(t, Form(conifer));

    /// <summary>A number in [0, 1) from a point and a salt, the same on every machine (the point is rounded to the hundredth of a world unit).</summary>
    internal static double Unit(P2 p, ulong salt)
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

/// <summary>
/// The palms under the canopy that a lidar survey can't see. In the Lowcountry sabal palmettos grow thick under the live
/// oaks, but lidar measures the top of the canopy, so the survey has only the oaks (and the palms standing in the open,
/// which <see cref="TreeShape.FormOf"/> makes palms by <see cref="TreeShape.PalmShare"/>); Harbour Town's woods looked
/// thin of palms. So under some of the broad crowns a palm is added, short enough to stand under its oak. They are
/// trees in play like any other (<see cref="Course.StandingTrees"/>), the same on every copy of the game: placed by a
/// hash of the oak's place and the region alone, and hashed into the fingerprint.
/// </summary>
public static class Understory
{
    /// <summary>The share of the big broad crowns (<see cref="MinHeightAbove"/>, <see cref="MinCrownAbove"/>) that have a palm under them, by region (none outside the Lowcountry).</summary>
    public static double PalmShare(Region region) => region == Region.Lowcountry ? 0.35 : 0;

    /// <summary>How tall a tree, and how wide its crown, must be to have a palm under it (wu): an oak's, not a sapling's.</summary>
    public const double MinHeightAbove = 12, MinCrownAbove = 3.5;

    /// <summary>The palms' height range and crown (wu): a sabal palmetto under the canopy, 5 to 9 m, fronds about 2.5 m round.</summary>
    public const double Shortest = 5, Tallest = 9, Crown = 2.3;

    /// <summary>No palm stands nearer than this to another tree's trunk (wu).</summary>
    private const double Room = 1.8;

    /// <summary>
    /// The palms to add under <paramref name="trees"/> (those standing, before any landmarks), in
    /// <paramref name="region"/>; <paramref name="allowed"/> says where a tree may stand at all (not a fairway, a tee's
    /// view, the sea). Empty outside the regions that have them.
    /// </summary>
    public static List<CourseTree> Palms(IReadOnlyList<CourseTree> trees, Region region, Func<P2, bool> allowed)
    {
        var palms = new List<CourseTree>();
        double share = PalmShare(region);
        if (share <= 0 || trees.Count == 0) return palms;
        const double cell = 4;
        var trunks = new Dictionary<(long, long), List<P2>>();
        void Add(P2 p)
        {
            var key = ((long)Math.Floor(p.X / cell), (long)Math.Floor(p.Z / cell));
            if (!trunks.TryGetValue(key, out var list)) trunks[key] = list = new List<P2>();
            list.Add(p);
        }
        bool Crowded(P2 p)
        {
            long cx = (long)Math.Floor(p.X / cell), cz = (long)Math.Floor(p.Z / cell);
            for (long i = cx - 1; i <= cx + 1; i++)
                for (long j = cz - 1; j <= cz + 1; j++)
                    if (trunks.TryGetValue((i, j), out var list) && list.Any(q => q.DistanceTo(p) < Room)) return true;
            return false;
        }
        foreach (var t in trees) Add(t.At);
        foreach (var t in trees)
        {
            if (t.Species != null || t.Understory || t.Height < MinHeightAbove || t.Crown < MinCrownAbove) continue;
            if (TreeShape.FormOf(t, region) != TreeForm.Broadleaf || TreeShape.Unit(t.At, 2) >= share) continue;
            double angle = TreeShape.Unit(t.At, 3) * 2 * Math.PI, reach = t.Crown * (0.4 + 0.4 * TreeShape.Unit(t.At, 4));
            var p = t.At + new P2(Math.Cos(angle), Math.Sin(angle)) * reach;
            if (Crowded(p) || !allowed(p)) continue;
            // Its fronds no higher than a little into the oak's crown.
            double tall = Math.Min(Shortest + (Tallest - Shortest) * TreeShape.Unit(t.At, 5), Math.Max(Shortest, TreeShape.CrownBottom(t, TreeForm.Broadleaf) + 2));
            palms.Add(new CourseTree(p, Math.Round(tall, 2), Crown, TreeKind.Group, Conifer: false,
                Lean: Math.Round(8 * TreeShape.Unit(t.At, 6), 1), Facing: Math.Round(360 * TreeShape.Unit(t.At, 7)), Wet: t.Wet, Understory: true));
            Add(p);
        }
        return palms;
    }
}
