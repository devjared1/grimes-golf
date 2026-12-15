namespace GrimesGolf.Core.Course;

/// <summary>
/// A building as it stands on the course: its floor, walls and roof worked out from its footprint, its heights and the
/// ground under it. Shared by the scenery (<c>Props.Buildings</c>, which draws it) and <see cref="BuildingField"/>
/// (which flies balls into it), so a ball meets a building where it's seen to be. Each floor is level at the highest
/// ground under the walls, and the walls go down past the lowest. Where the heights were measured
/// (<see cref="CourseBuilding.Eave"/>, <see cref="CourseBuilding.Top"/>, above the ground round the building) the walls
/// go up to the eave and the roof to the top: flat where the two are within <see cref="CourseBuilding.FlatWithin"/>,
/// else hipped. Where they weren't, a shed is a storey, anything the size of a clubhouse a tall one, with a hipped
/// roof. A hipped roof's ridge runs the footprint's long way, as much shorter than it as the building is wide.
/// </summary>
public sealed class BuildingShape
{
    /// <summary>Lowest a measured wall is drawn above the floor (wu): the lidar's eave on a slope can be below the floor's high side.</summary>
    public const double LowestWall = 2.2;

    /// <summary>How far a flat roof is drawn above its walls' top (wu).</summary>
    public const double FlatRoofLift = 0.05;

    public CourseBuilding Building { get; }
    public Polygon Footprint => Building.Footprint;

    /// <summary>The lowest ground under the walls, the floor (the highest), and the ground round it (their middle).</summary>
    public double Low { get; }
    public double Floor { get; }
    public double Ground { get; }

    /// <summary>The walls' top and the ridge's height (the same as the eave's for a flat roof).</summary>
    public double Eave { get; }
    public double Ridge { get; }

    /// <summary>The ends of a hipped roof's ridge (one point where the footprint is square).</summary>
    public P2 RidgeFrom { get; }
    public P2 RidgeTo { get; }

    public bool Flat { get; }

    /// <summary>The roof's highest point.</summary>
    public double Top => Flat ? Eave + FlatRoofLift : Ridge;

    private BuildingShape(CourseBuilding building, double low, double floor, double ground, double eave, double ridge, P2 r0, P2 r1, bool flat)
    {
        Building = building;
        (Low, Floor, Ground, Eave, Ridge, RidgeFrom, RidgeTo, Flat) = (low, floor, ground, eave, ridge, r0, r1, flat);
    }

    /// <summary>The building on the ground (<paramref name="groundAt"/>); null for a footprint that isn't one (under three corners, no area).</summary>
    public static BuildingShape? Of(CourseBuilding building, Func<P2, double> groundAt)
    {
        var pts = building.Footprint.Points;
        if (pts.Count < 3 || building.Footprint.Area < 1e-3) return null;

        // The ground under the walls, sampled along them: the floor is level with its highest point, and the footing
        // goes down past its lowest. The measured heights are from the ground round the building: the middle of these.
        var under = new List<double>();
        for (int i = 0; i < pts.Count; i++)
        {
            P2 a = pts[i], b = pts[(i + 1) % pts.Count];
            int steps = Math.Max(1, (int)(a.DistanceTo(b) / 2));
            for (int s = 0; s < steps; s++) under.Add(groundAt(a + (b - a) * ((double)s / steps)));
        }
        under.Sort();
        double low = under[0], floor = under[^1], ground = under[under.Count / 2];

        // The footprint's own long way (the smallest rectangle round it, any way round), for the ridge.
        var (along, across, u0, u1, v0, v1) = Frame(pts);
        double length = u1 - u0, width = v1 - v0;
        double narrow = Math.Min(length, width);

        double eave, ridge;
        bool flat = building.FlatRoof;
        if (building.Eave is { } measuredEave)
        {
            eave = Math.Max(ground + measuredEave, floor + LowestWall);
            double rise = building.Top is { } top ? ground + top - eave : Math.Clamp(narrow * 0.28, 1.2, 4.5);
            // (A chimney or a tower in the top is no ridge: the roof's pitch is kept to what a roof that wide could have.)
            ridge = eave + Math.Clamp(rise, 0.6, Math.Max(0.6, narrow * 0.6));
        }
        else
        {
            var box = building.Footprint.Box;
            eave = floor + ((box.Max.X - box.Min.X) * (box.Max.Z - box.Min.Z) > 250 ? 4.2 : 3.0);
            ridge = eave + Math.Clamp(narrow * 0.28, 1.2, 4.5);
            if (building.Top is { } top) ridge = Math.Max(ridge, ground + top);
        }
        if (flat) { eave = Math.Max(eave, ground + building.Top!.Value); ridge = eave; }

        // The ridge: along the longer side, as much shorter than it as the building is wide (a hip at each end).
        bool longU = length >= width;
        double half = Math.Max(0, (Math.Max(length, width) - narrow) / 2), mu = (u0 + u1) / 2, mv = (v0 + v1) / 2;
        P2 At(double u, double v) => along * u + across * v;
        P2 r0 = longU ? At(mu - half, mv) : At(mu, mv - half);
        P2 r1 = longU ? At(mu + half, mv) : At(mu, mv + half);
        return new BuildingShape(building, low, floor, ground, eave, ridge, r0, r1, flat);
    }

    /// <summary>The point on the ridge nearest <paramref name="p"/> (a hipped roof's faces run up to it).</summary>
    public P2 RidgeNearest(P2 p)
    {
        var d = RidgeTo - RidgeFrom;
        double len2 = d.X * d.X + d.Z * d.Z;
        double t = len2 < 1e-12 ? 0 : Math.Clamp(((p.X - RidgeFrom.X) * d.X + (p.Z - RidgeFrom.Z) * d.Z) / len2, 0, 1);
        return RidgeFrom + d * t;
    }

    /// <summary>
    /// The roof's height over a point inside the footprint: a flat roof's, or on a hipped one, rising from the eave at
    /// the walls to the ridge in proportion to how far the point is from the nearest wall and from the ridge (each face
    /// a plane where the footprint is a rectangle; near enough elsewhere).
    /// </summary>
    public double RoofAt(P2 p)
    {
        if (Flat) return Eave + FlatRoofLift;
        double toWall = WallDistance(p), toRidge = p.DistanceTo(RidgeNearest(p));
        double sum = toWall + toRidge;
        return sum < 1e-9 ? Ridge : Eave + (Ridge - Eave) * toWall / sum;
    }

    /// <summary>The roof's outward (upward) normal over a point inside the footprint, as (X, Y, Z).</summary>
    public (double X, double Y, double Z) RoofNormal(P2 p)
    {
        if (Flat) return (0, 1, 0);
        const double h = 0.05;
        double dx = (RoofAt(p + new P2(h, 0)) - RoofAt(p - new P2(h, 0))) / (2 * h);
        double dz = (RoofAt(p + new P2(0, h)) - RoofAt(p - new P2(0, h))) / (2 * h);
        double n = Math.Sqrt(dx * dx + 1 + dz * dz);
        return (-dx / n, 1 / n, -dz / n);
    }

    /// <summary>How far a point is from the nearest wall (along the ground).</summary>
    public double WallDistance(P2 p)
    {
        var pts = Footprint.Points;
        double best = double.MaxValue;
        for (int i = 0, j = pts.Count - 1; i < pts.Count; j = i++) best = Math.Min(best, Strip.SegmentDistance(p, pts[j], pts[i]));
        return best;
    }

    /// <summary>
    /// The way out of the wall nearest <paramref name="p"/> toward <paramref name="outside"/> (a unit, across the
    /// ground): the wall the segment between them crosses, else the nearest one.
    /// </summary>
    public P2 WallNormal(P2 p, P2 outside)
    {
        var pts = Footprint.Points;
        int best = -1;
        double nearest = double.MaxValue;
        for (int i = 0, j = pts.Count - 1; i < pts.Count; j = i++)
        {
            double d = Crosses(outside, p, pts[j], pts[i]) ? -1 : Strip.SegmentDistance(p, pts[j], pts[i]);
            if (d < nearest) { nearest = d; best = i; }
        }
        var a = pts[(best + pts.Count - 1) % pts.Count];
        var e = pts[best] - a;
        double len = Math.Max(e.Length, 1e-9);
        var n = new P2(-e.Z / len, e.X / len);
        var toOutside = outside - p;
        return n.X * toOutside.X + n.Z * toOutside.Z >= 0 ? n : n * -1;
    }

    private static bool Crosses(P2 p, P2 q, P2 a, P2 b)
    {
        static double Cross(P2 o, P2 u, P2 v) => (u.X - o.X) * (v.Z - o.Z) - (u.Z - o.Z) * (v.X - o.X);
        double d1 = Cross(a, b, p), d2 = Cross(a, b, q), d3 = Cross(p, q, a), d4 = Cross(p, q, b);
        return (d1 > 0) != (d2 > 0) && (d3 > 0) != (d4 > 0);
    }

    /// <summary>
    /// The smallest rectangle round the points, any way round: the direction of its first side (a unit vector), the one
    /// square to it, and the rectangle's extent along each.
    /// </summary>
    public static (P2 Along, P2 Across, double U0, double U1, double V0, double V1) Frame(IReadOnlyList<P2> pts)
    {
        (P2, P2, double, double, double, double) best = default;
        double bestArea = double.MaxValue;
        for (int i = 0; i < pts.Count; i++)
        {
            var d = pts[(i + 1) % pts.Count] - pts[i];
            double len = d.Length;
            if (len < 1e-6) continue;
            var u = d * (1 / len);
            var v = new P2(-u.Z, u.X);
            double a0 = double.MaxValue, a1 = double.MinValue, b0 = double.MaxValue, b1 = double.MinValue;
            foreach (var p in pts)
            {
                double pu = p.X * u.X + p.Z * u.Z, pv = p.X * v.X + p.Z * v.Z;
                a0 = Math.Min(a0, pu); a1 = Math.Max(a1, pu); b0 = Math.Min(b0, pv); b1 = Math.Max(b1, pv);
            }
            double rect = (a1 - a0) * (b1 - b0);
            if (rect < bestArea) { bestArea = rect; best = (u, v, a0, a1, b0, b1); }
        }
        return best;
    }
}

/// <summary>
/// Where a ball met a building: the face's outward normal (X, Y, Z: a wall's is level, a roof's points up), whether
/// it was the roof, and the roof's height there.
/// </summary>
public readonly record struct BuildingHit(double NX, double NY, double NZ, bool Roof, double RoofY);

/// <summary>
/// The course's buildings as things a ball can hit, shaped as they're drawn (<see cref="BuildingShape"/>): solid from
/// the ground up to the roof, walls straight up from the footprint and the roof flat or hipped. A ball comes off a wall
/// or a roof as off any hard face (<see cref="HoleRound"/> bounces it), and one that comes to rest on a roof is dropped
/// clear of the building as from any immovable obstruction (or is out of bounds, if the building is).
/// </summary>
public sealed class BuildingField
{
    private const double CellSize = 25;
    /// <summary>A building whose walls are this close to where the ball was played from isn't in the way (wu).</summary>
    private const double ClearOfStart = 0.3;

    private readonly record struct Solid(BuildingShape Shape, Bounds Box);
    private readonly Dictionary<(int, int), List<Solid>> _cells = new();

    /// <summary>The buildings that stand (each once).</summary>
    public IReadOnlyList<BuildingShape> Shapes { get; }

    public BuildingField(IEnumerable<CourseBuilding> buildings, Terrain? terrain)
    {
        var shapes = new List<BuildingShape>();
        foreach (var b in buildings)
        {
            if (BuildingShape.Of(b, p => terrain?.HeightAt(p) ?? 0) is not { } shape) continue;
            shapes.Add(shape);
            var box = b.Footprint.Box;
            var solid = new Solid(shape, box);
            var (x0, z0) = Cell(box.Min);
            var (x1, z1) = Cell(box.Max);
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                {
                    if (!_cells.TryGetValue((x, z), out var cell)) _cells[(x, z)] = cell = new List<Solid>();
                    cell.Add(solid);
                }
        }
        Shapes = shapes;
    }

    public bool IsEmpty => Shapes.Count == 0;

    private static (int, int) Cell(P2 p) => ((int)Math.Floor(p.X / CellSize), (int)Math.Floor(p.Z / CellSize));

    /// <summary>The building a point (<paramref name="flat"/>, <paramref name="y"/> high) is inside, if any.</summary>
    private BuildingShape? Inside(P2 flat, double y, P2 start)
    {
        if (!_cells.TryGetValue(Cell(flat), out var cell)) return null;
        foreach (var s in cell)
        {
            if (!s.Box.Contains(flat) || y > s.Shape.Top || y < s.Shape.Low - 1) continue;
            var footprint = s.Shape.Footprint;
            if (!footprint.Contains(flat) || y > s.Shape.RoofAt(flat)) continue;
            if (footprint.IsNear(start, ClearOfStart)) continue;
            return s.Shape;
        }
        return null;
    }

    /// <summary>
    /// Whether a ball moving from <paramref name="from"/> (<paramref name="fromY"/> high) to <paramref name="to"/>
    /// (<paramref name="toY"/>) goes into a building, and if so the face it went in by: the roof where it came down from
    /// over the footprint (or from above the eaves), else a wall. <paramref name="start"/> is where the shot was played from.
    /// </summary>
    public bool Meets(P2 from, double fromY, P2 to, double toY, P2 start, out BuildingHit hit)
    {
        hit = default;
        if (Inside(to, toY, start) is not { } shape) return false;
        var footprint = shape.Footprint;
        bool wasOver = footprint.Contains(from);
        bool wasInside = wasOver && fromY <= shape.RoofAt(from);
        bool roof = wasInside
            ? shape.RoofAt(to) - toY < shape.WallDistance(to)   // (already in: out by the nearest face)
            : wasOver || fromY > shape.Eave;
        if (roof)
        {
            var (nx, ny, nz) = shape.RoofNormal(to);
            hit = new BuildingHit(nx, ny, nz, true, shape.RoofAt(to));
        }
        else
        {
            var n = shape.WallNormal(to, wasInside ? to + (to - shape.Footprint.Centroid) : from);
            hit = new BuildingHit(n.X, 0, n.Z, false, shape.RoofAt(to));
        }
        return true;
    }

    /// <summary>
    /// Whether a ball on the ground at <paramref name="p"/> would be inside a building, or within
    /// <paramref name="margin"/> of its walls (on its roof, or where it can't be played from): it's dropped clear.
    /// </summary>
    public bool Covers(P2 p, double margin = 0)
    {
        if (!_cells.TryGetValue(Cell(p), out var cell))
        {
            if (margin <= 0) return false;
            cell = null;
        }
        if (margin > 0)
        {
            // (A building in the next cell can be within the margin.)
            var (cx, cz) = Cell(p);
            for (int x = cx - 1; x <= cx + 1; x++)
                for (int z = cz - 1; z <= cz + 1; z++)
                    if (_cells.TryGetValue((x, z), out var near))
                        foreach (var s in near)
                            if (s.Box.Expand(margin).Contains(p) && s.Shape.Footprint.IsNear(p, margin)) return true;
            return false;
        }
        foreach (var s in cell!)
            if (s.Box.Contains(p) && s.Shape.Footprint.Contains(p)) return true;
        return false;
    }
}
