namespace GrimesGolf.Core.Course;

/// <summary>Where a shot met a tree: on the path's segment from <see cref="Index"/>, at this point and moving at this velocity (wu/s).</summary>
public readonly record struct TreeContact(int Index, FlightPoint At, double VelocityX, double VelocityY, double VelocityZ, bool Trunk, P2 TreeAt)
{
    /// <summary>The prop met, when it wasn't a tree (a grandstand, a tower).</summary>
    public PropKind? Prop { get; init; }

    /// <summary>The building's face met, when it was a building (<see cref="At"/> is then the ball's last point outside it).</summary>
    public BuildingHit? Building { get; init; }
}

/// <summary>
/// The course's trees as things a ball can hit, shaped as they're drawn (<see cref="TreeShape"/>: a conifer narrows
/// to its tip, a broadleaf crown sits high on its trunk, a palm is a bare trunk under a small crown), so a ball only meets a tree where the tree is seen to be. A
/// trunk stops whatever reaches it. A crown is mostly air, so a ball flying through has a chance of meeting a branch
/// that grows with how far it travels inside: a clip of the edge usually gets through, the full width of a big tree
/// usually doesn't, and woods are thicker than a lone tree. The chance comes from the caller's random numbers, so the
/// same shot can be played back the same way.
/// </summary>
public sealed class TreeField
{
    private const double CellSize = 25;
    /// <summary>Distance a ball flies through a crown, on average, before meeting a branch (wu).</summary>
    private const double OpenCrownReach = 8, DenseCrownReach = 5;
    /// <summary>The same through a column's arms (wu): a few solid arms round a stem, with more air between than a crown has.</summary>
    private const double ColumnArmsReach = 16;
    /// <summary>How finely a path is checked (wu). Crowns are world units across and trunks are checked by closest approach.</summary>
    private const double Step = 0.5;
    /// <summary>A tree this close to where the ball was played from is the player's problem, not an obstacle (wu): no stance is that exact.</summary>
    private const double ClearOfStart = 1.5;
    /// <summary>The ball is off the clubface this far before a crown can catch it (wu): hanging branches are not modeled.</summary>
    private const double CrownClearOfStart = 3;

    /// <param name="Base">Height of the foot of the drawn tree (its ground less <see cref="TreeShape.Sunk"/>).</param>
    /// <param name="Crown">How far the crown reaches at its widest (wu), for finding the trees near a point.</param>
    private readonly record struct Tree(CourseTree Source, P2 At, double Base, double Height, double Crown, TreeForm Form, double Width,
                                        double CrownBottom, double TrunkRadius, double Reach);

    private readonly Dictionary<(int, int), List<Tree>> _cells = new();

    /// <param name="region">Where the course is, which says whether some of its trees are palms (<see cref="TreeShape.FormOf"/>).</param>
    public TreeField(IEnumerable<CourseTree> trees, Terrain? terrain, Region region = Region.Southeast)
    {
        foreach (var t in trees)
        {
            if (t.Height <= 0 || t.Crown <= 0) continue;
            var form = TreeShape.FormOf(t, region);
            double width = TreeShape.Width(t, form);
            double widest = width * TreeShape.Reach(form);
            var tree = new Tree(t, t.At, (terrain?.HeightAt(t.At) ?? 0) - TreeShape.Sunk, t.Height, widest, form, width,
                TreeShape.CrownBottom(t, form), TreeShape.TrunkRadius(t, form),
                form == TreeForm.Column ? ColumnArmsReach : t.Kind == TreeKind.Dense ? DenseCrownReach : OpenCrownReach);
            var (x0, z0) = Cell(new P2(t.At.X - widest, t.At.Z - widest));
            var (x1, z1) = Cell(new P2(t.At.X + widest, t.At.Z + widest));
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                {
                    if (!_cells.TryGetValue((x, z), out var cell)) _cells[(x, z)] = cell = new List<Tree>();
                    cell.Add(tree);
                }
        }
    }

    private static (int, int) Cell(P2 p) => ((int)Math.Floor(p.X / CellSize), (int)Math.Floor(p.Z / CellSize));

    // L2 (props): grandstands, towers and the like, met along the same path as the trees.
    /// <summary>The course's solid props (null = none). A ball meeting one comes off it as off a trunk.</summary>
    public PropField? Props { get; init; }

    /// <summary>The course's buildings (null = none). A ball meeting one comes off its wall or roof.</summary>
    public BuildingField? Buildings { get; init; }

    /// <summary>The first tree this path meets, if any. <paramref name="start"/> is where the shot was played from.</summary>
    public TreeContact? FirstContact(IReadOnlyList<FlightPoint> path, P2 start, Random random)
    {
        for (int i = 0; i + 1 < path.Count; i++)
        {
            var a = path[i];
            var b = path[i + 1];
            double dt = b.T - a.T;
            if (dt <= 0) continue;
            double length = Math.Sqrt(Sq(b.X - a.X) + Sq(b.Y - a.Y) + Sq(b.Z - a.Z));
            if (length < 1e-6) continue;
            int steps = Math.Max(1, (int)Math.Ceiling(length / Step));
            double ds = length / steps;
            var before = a;
            for (int s = 1; s <= steps; s++)
            {
                double f = (double)s / steps;
                var at = new FlightPoint(a.T + dt * f, a.X + (b.X - a.X) * f, a.Y + (b.Y - a.Y) * f, a.Z + (b.Z - a.Z) * f);
                var flat = new P2(at.X, at.Z);
                // A building: off its wall or roof, from the last point outside it.
                if (Buildings != null && Buildings.Meets(new P2(before.X, before.Z), before.Y, flat, at.Y, start, out var face))
                    return new TreeContact(i, before, (b.X - a.X) / dt, (b.Y - a.Y) / dt, (b.Z - a.Z) / dt, false, new P2(before.X, before.Z)) { Building = face };
                before = at;
                // L2 (props): off the face it met (as a trunk: `TreeAt` is a step back through it), or about in it from the top (as a branch).
                if (Props != null && Props.Meets(flat, at.Y, start, out var away, out var prop))
                    return new TreeContact(i, at, (b.X - a.X) / dt, (b.Y - a.Y) / dt, (b.Z - a.Z) / dt, away.Length > 0, flat - away) { Prop = prop?.Kind };
                if (!_cells.TryGetValue(Cell(flat), out var cell)) continue;
                double fromStart = flat.DistanceTo(start);
                foreach (var tree in cell)
                {
                    if (tree.At.DistanceTo(start) < ClearOfStart) continue;
                    if (!Meets(tree, flat, at.Y, ds, fromStart, random, out bool trunk)) continue;
                    return new TreeContact(i, at, (b.X - a.X) / dt, (b.Y - a.Y) / dt, (b.Z - a.Z) / dt, trunk, tree.At);
                }
            }
        }
        return null;
    }

    private static bool Meets(in Tree t, P2 flat, double y, double ds, double fromStart, Random random, out bool trunk)
    {
        double across = flat.DistanceTo(t.At), up = y - t.Base;
        trunk = false;
        // (A rolling ball can sit a little under the tree's own ground height on a slope.)
        if (up < 0 || up > t.Height || across > t.Crown) return false;
        // Half a step's grace, so a fast ball can't slip past a trunk between two checks.
        if (up < t.CrownBottom || t.Form == TreeForm.Column && across <= t.TrunkRadius + Step / 2)
        {
            // (A column's stem is solid to its top.)
            trunk = across <= t.TrunkRadius + Step / 2;
            return trunk;
        }
        if (fromStart < CrownClearOfStart) return false;
        if (across > TreeShape.CrownRadiusAt(t.Source, t.Form, t.Width, up)) return false;
        // (A column's arms are as hard as its stem: the ball comes off them, not down through them.)
        trunk = t.Form == TreeForm.Column;
        return random.NextDouble() < 1 - Math.Exp(-ds / t.Reach);
    }

    private static double Sq(double v) => v * v;
}
