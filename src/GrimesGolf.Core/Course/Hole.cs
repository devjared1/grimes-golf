namespace GrimesGolf.Core.Course;

/// <summary>
/// What the ball is sitting on. <see cref="Fringe"/> is the collar around a green; <see cref="Rough"/> is the first
/// cut beside the fairways, tees and greens, and <see cref="DeepRough"/> everything further out. A ball that stops on
/// a <see cref="CartPath"/> gets free relief (<see cref="HoleRound"/>), so it's never played from there.
/// </summary>
public enum Lie
{
    Tee, Fairway, Fringe, Rough, DeepRough, Green, Bunker, Water, OutOfBounds, CartPath,
    /// <summary>The desert floor: what a desert course's ground is where nobody waters it (<see cref="NativeGround"/>).</summary>
    Desert,
    /// <summary>Under the pines: a bed of fallen needles over firm ground.</summary>
    PineStraw,
    /// <summary>Sand that isn't a bunker: dunes, washes and waste areas, as the map marks them.</summary>
    Waste,
    /// <summary>Marsh: wet ground under tall grass.</summary>
    Marsh,
}

/// <summary>A patch of ground the map marks as something other than grass (<see cref="Hole.NativeAreas"/>).</summary>
public sealed record NativeArea(NativeGround Kind, Shape Shape);

/// <summary>A ground point in world units, in the same frame as <see cref="FlightPoint"/>: X forward from the tee, Z right.</summary>
public readonly record struct P2(double X, double Z)
{
    public static P2 operator +(P2 a, P2 b) => new(a.X + b.X, a.Z + b.Z);
    public static P2 operator -(P2 a, P2 b) => new(a.X - b.X, a.Z - b.Z);
    public static P2 operator *(P2 a, double k) => new(a.X * k, a.Z * k);
    public double Length => Math.Sqrt(X * X + Z * Z);
    public double DistanceTo(P2 o) => (this - o).Length;
}

public abstract record Shape
{
    public abstract bool Contains(P2 p);
    /// <summary>Approximate distance from the shape's edge (0 or negative inside).</summary>
    public abstract double DistanceTo(P2 p);
    /// <summary>Axis-aligned box around the shape (for quick rejection).</summary>
    public abstract Bounds Box { get; }

    /// <summary>True if <paramref name="p"/> is inside the shape or within <paramref name="margin"/> of it.</summary>
    public bool IsNear(P2 p, double margin) => Box.Expand(margin).Contains(p) && DistanceTo(p) <= margin;
}

/// <summary>A (rotated) ellipse, used for greens, bunkers and ponds.</summary>
public sealed record Ellipse(P2 Center, double RadiusX, double RadiusZ, double RotationDeg = 0) : Shape
{
    public override bool Contains(P2 p)
    {
        var (u, v) = Local(p);
        return (u * u) / (RadiusX * RadiusX) + (v * v) / (RadiusZ * RadiusZ) <= 1;
    }

    public override double DistanceTo(P2 p) => p.DistanceTo(Center) - Math.Max(RadiusX, RadiusZ);

    public override Bounds Box => Bounds.Around(Center, Math.Max(RadiusX, RadiusZ));

    /// <summary>Points around the edge, for rendering.</summary>
    public IReadOnlyList<P2> Outline(int segments = 40)
    {
        double r = RotationDeg * Math.PI / 180, c = Math.Cos(r), s = Math.Sin(r);
        var pts = new P2[segments];
        for (int i = 0; i < segments; i++)
        {
            double a = 2 * Math.PI * i / segments, u = Math.Cos(a) * RadiusX, v = Math.Sin(a) * RadiusZ;
            pts[i] = Center + new P2(u * c - v * s, u * s + v * c);
        }
        return pts;
    }

    private (double U, double V) Local(P2 p)
    {
        double r = -RotationDeg * Math.PI / 180, dx = p.X - Center.X, dz = p.Z - Center.Z;
        return (dx * Math.Cos(r) - dz * Math.Sin(r), dx * Math.Sin(r) + dz * Math.Cos(r));
    }
}

/// <summary>A polyline with a width (round ends), used for fairways and creeks.</summary>
public sealed record Strip(IReadOnlyList<P2> Points, double Width) : Shape
{
    public override bool Contains(P2 p) => DistanceTo(p) <= 0;

    public override double DistanceTo(P2 p)
    {
        double best = double.MaxValue;
        for (int i = 0; i < Points.Count - 1; i++) best = Math.Min(best, SegmentDistance(p, Points[i], Points[i + 1]));
        return best - Width / 2;
    }

    public override Bounds Box { get; } = Bounds.Of(Points).Expand(Width / 2);

    internal static double SegmentDistance(P2 p, P2 a, P2 b)
    {
        var ab = b - a;
        double len2 = ab.X * ab.X + ab.Z * ab.Z;
        double t = len2 == 0 ? 0 : Math.Clamp(((p.X - a.X) * ab.X + (p.Z - a.Z) * ab.Z) / len2, 0, 1);
        return p.DistanceTo(a + ab * t);
    }
}

/// <summary>Any simple polygon (concave is fine), used for mapped greens, tees, bunkers, water and boundaries.</summary>
public sealed record Polygon(IReadOnlyList<P2> Points) : Shape
{
    public override Bounds Box { get; } = Bounds.Of(Points);

    /// <summary>Parts cut out of it (the islands in a pond): a point inside one isn't in the polygon.</summary>
    public IReadOnlyList<Polygon> Holes { get; init; } = Array.Empty<Polygon>();

    public override bool Contains(P2 p)
    {
        if (!Box.Contains(p)) return false;
        bool inside = false;
        for (int i = 0, j = Points.Count - 1; i < Points.Count; j = i++)
        {
            P2 a = Points[i], b = Points[j];
            if ((a.Z > p.Z) != (b.Z > p.Z) && p.X < (b.X - a.X) * (p.Z - a.Z) / (b.Z - a.Z) + a.X) inside = !inside;
        }
        if (!inside) return false;
        foreach (var hole in Holes) if (hole.Contains(p)) return false;
        return true;
    }

    public override double DistanceTo(P2 p)
    {
        double best = EdgeDistance(p);
        foreach (var hole in Holes)
        {
            // (Only an island whose box is nearer than the shore found so far can be nearer still: a pond can have hundreds.)
            var b = hole.Box;
            double dx = Math.Max(Math.Max(b.Min.X - p.X, p.X - b.Max.X), 0), dz = Math.Max(Math.Max(b.Min.Z - p.Z, p.Z - b.Max.Z), 0);
            if (dx * dx + dz * dz < best * best) best = Math.Min(best, hole.EdgeDistance(p));
        }
        return Contains(p) ? -best : best;
    }

    private double EdgeDistance(P2 p)
    {
        double best = double.MaxValue;
        for (int i = 0, j = Points.Count - 1; i < Points.Count; j = i++) best = Math.Min(best, Strip.SegmentDistance(p, Points[j], Points[i]));
        return best;
    }

    public P2 Centroid => new(Points.Average(p => p.X), Points.Average(p => p.Z));

    /// <summary>
    /// The outline with its corners rounded off (Chaikin corner cutting, <paramref name="passes"/> times), the way a
    /// mower turns: each corner sharper than a few degrees is cut at most <paramref name="maxCut"/> world units back along
    /// both edges, and never more than a quarter of an edge, so straight runs and the shape's size stay as mapped.
    /// </summary>
    public Polygon Rounded(double maxCut = 2.5, int passes = 3)
    {
        var pts = Points.ToList();
        for (int pass = 0; pass < passes && pts.Count >= 3; pass++)
        {
            var next = new List<P2>(pts.Count * 2);
            for (int i = 0; i < pts.Count; i++)
            {
                P2 prev = pts[(i + pts.Count - 1) % pts.Count], cur = pts[i], after = pts[(i + 1) % pts.Count];
                P2 a = prev - cur, b = after - cur;
                double la = a.Length, lb = b.Length;
                if (la < 1e-6 || lb < 1e-6) { next.Add(cur); continue; }
                double cos = (a.X * b.X + a.Z * b.Z) / (la * lb);
                if (cos < -0.995) { next.Add(cur); continue; }   // nearly straight on: nothing to round
                double cut = Math.Min(maxCut, Math.Min(la, lb) * 0.25);
                next.Add(cur + a * (cut / la));
                next.Add(cur + b * (cut / lb));
            }
            pts = next;
            maxCut /= 2;   // each pass cuts the new, gentler corners by less
        }
        return new Polygon(pts);
    }

    /// <summary>Enclosed area in wu².</summary>
    public double Area
    {
        get
        {
            double a = 0;
            for (int i = 0, j = Points.Count - 1; i < Points.Count; j = i++) a += Points[j].X * Points[i].Z - Points[i].X * Points[j].Z;
            return Math.Abs(a) / 2;
        }
    }
}

public readonly record struct Bounds(P2 Min, P2 Max)
{
    public bool Contains(P2 p) => p.X >= Min.X && p.X <= Max.X && p.Z >= Min.Z && p.Z <= Max.Z;
    public P2 Center => new((Min.X + Max.X) / 2, (Min.Z + Max.Z) / 2);
    public Bounds Expand(double d) => new(Min - new P2(d, d), Max + new P2(d, d));
    public Bounds Union(Bounds o) => new(new P2(Math.Min(Min.X, o.Min.X), Math.Min(Min.Z, o.Min.Z)), new P2(Math.Max(Max.X, o.Max.X), Math.Max(Max.Z, o.Max.Z)));

    public static Bounds Around(P2 c, double r) => new(c - new P2(r, r), c + new P2(r, r));

    public static Bounds Of(IEnumerable<P2> points)
    {
        double x0 = double.MaxValue, z0 = double.MaxValue, x1 = double.MinValue, z1 = double.MinValue;
        foreach (var p in points) { x0 = Math.Min(x0, p.X); z0 = Math.Min(z0, p.Z); x1 = Math.Max(x1, p.X); z1 = Math.Max(z1, p.Z); }
        return new(new P2(x0, z0), new P2(x1, z1));
    }
}

/// <summary>
/// One hole. Coordinates are world units; for the test holes the tee is at the origin with X toward the hole and Z right,
/// for a mapped course every hole shares one frame (X north, Z east).
/// <see cref="TeeAim"/> is where the tee shot is aimed by default (the landing area on longer holes).
/// <see cref="Bounds"/> frames the hole; it is also the out-of-bounds line unless <see cref="Boundary"/> is set.
/// </summary>
public sealed record Hole(
    int Number, string Name, int Par, P2 Tee, P2 Pin, P2 TeeAim,
    IReadOnlyList<Shape> Fairways, IReadOnlyList<Shape> Greens, IReadOnlyList<Shape> Bunkers, IReadOnlyList<Shape> Water,
    Bounds Bounds)
{
    public const double TeeBoxRadius = 5;
    /// <summary>Width of the fringe (collar) around greens, m.</summary>
    public const double FringeWidth = 1.8;
    /// <summary>Width of the first cut of rough around fairways, tees and greens (with fringe), m; beyond it is deep rough.</summary>
    public const double FirstCutWidth = 9;

    /// <summary>Mapped tee boxes (count as the tee lie). Empty for the test holes, which use a radius around <see cref="Tee"/>.</summary>
    public IReadOnlyList<Shape> Tees { get; init; } = Array.Empty<Shape>();

    /// <summary>Cart paths (concrete; free relief when the ball stops on one).</summary>
    public IReadOnlyList<Shape> CartPaths { get; init; } = Array.Empty<Shape>();

    /// <summary>The cart paths that bridge water (also in <see cref="CartPaths"/>): a ball on one is on the path, not in the water.</summary>
    public IReadOnlyList<Shape> Bridges { get; init; } = Array.Empty<Shape>();

    /// <summary>The in-bounds areas (e.g. the course property). When null, out of bounds is outside <see cref="Bounds"/>.</summary>
    public IReadOnlyList<Shape>? Boundary { get; init; }

    /// <summary>The mapped hole line, tee to pin (dog-leg points included), if known.</summary>
    public IReadOnlyList<P2>? Route { get; init; }

    /// <summary>What the ground is beyond the turf (<see cref="RegionLook.Native"/>): grass unless the course's region says otherwise.</summary>
    public NativeGround Native { get; init; }

    /// <summary>
    /// The grass the map marks out besides the fairways (its rough, and any other watered grass), where a course maps
    /// it: with <see cref="Native"/> ground, what's outside these is the native ground. Empty where it isn't mapped,
    /// and then the grass is taken to run <see cref="NativeFrom"/> out from the fairways, tees and greens.
    /// </summary>
    public IReadOnlyList<Shape> Turf { get; init; } = Array.Empty<Shape>();

    /// <summary>How far the watered grass runs from fairways, tees and greens where the map doesn't say, m.</summary>
    public const double NativeFrom = 30;

    /// <summary>
    /// Whether a point that's on no mown or built surface is on grass (rough) and not on native ground. Always, where
    /// the native ground is grass.
    /// </summary>
    public bool OnTurf(P2 p)
    {
        if (Native == NativeGround.Grass) return true;
        if (Turf.Count > 0) return Turf.Any(t => t.Box.Contains(p) && t.Contains(p));
        return p.DistanceTo(Tee) <= TeeBoxRadius + NativeFrom
            || Fairways.Any(f => Within(f, p, NativeFrom)) || Tees.Any(t => Within(t, p, NativeFrom)) || Greens.Any(g => Within(g, p, NativeFrom));
    }

    /// <summary>
    /// Ground the map marks as something else than grass: sand that isn't a bunker and marsh (which are what they are
    /// right up to the fairway's edge), then the woods whose floor is pine straw where the region's is (which begin
    /// beyond the first cut, as woods are mapped loosely). The first that holds a point says what it is.
    /// </summary>
    public IReadOnlyList<NativeArea> NativeAreas { get; init; } = Array.Empty<NativeArea>();

    /// <summary>The lie a kind of native ground is (deep rough where it's grass).</summary>
    public static Lie LieOf(NativeGround ground) => ground switch
    {
        NativeGround.Desert => Lie.Desert, NativeGround.PineStraw => Lie.PineStraw, NativeGround.Sand => Lie.Waste,
        NativeGround.Marsh => Lie.Marsh, _ => Lie.DeepRough,
    };

    /// <summary>
    /// The sea beside the course, as it is drawn over the course's ground (null for most courses): ground it covers is
    /// water, so that a ball that goes where the sea is drawn splashes and is replayed, and never rolls on along the
    /// bed under the surface. Out of bounds as well (the penalty and the replay are the same, and it's water the
    /// player sees); in bounds, everywhere but the course's built surfaces as the map has them (bunkers, greens and
    /// their fringe, tees, paths, mapped fairways), which play as themselves and over which the sea isn't drawn. (Not
    /// a fairway generated along a hole's line where the map has none, a strip: the sea knows better than that guess.)
    /// Set from the land around when the course loads (<see cref="CoursePack"/>).
    /// </summary>
    public SeaSheet? Sea { get; init; }

    /// <summary>
    /// The height of the water's surface over a point that is <see cref="Lie.Water"/> (the course's frame), where it
    /// lies level above the ground: the sea's, or a pond's (<see cref="Terrain.WaterLevel"/>). Null where there's no
    /// such surface (dry ground, a creek that follows the ground). A splash is drawn there, not on the bed. Inside a
    /// pond's outline the pond's own level wins over a sea the land around puts there too (the sea's sheet isn't drawn
    /// over a pond that lies level: <c>TerrainGround</c>).
    /// </summary>
    public double? WaterSurfaceAt(P2 p, Terrain? terrain)
    {
        if (terrain != null)
            foreach (var w in Water)
                if (w.Box.Contains(p) && w.Contains(p) && terrain.WaterLevel(w) is { } level) return level;
        if (Sea != null && Sea.Covers(p) && LieAt(p) == Lie.Water) return Sea.Top;
        return null;
    }

    public bool InBounds(P2 p) => Boundary == null ? Bounds.Contains(p) : Boundary.Any(b => b.Contains(p));

    public Lie LieAt(P2 p)
    {
        if (!InBounds(p)) return Sea != null && Sea.Covers(p) ? Lie.Water : Lie.OutOfBounds;
        if (Bridges.Count > 0 && Bridges.Any(b => b.Contains(p))) return Lie.CartPath;
        if (Water.Any(w => w.Contains(p))) return Lie.Water;
        if (Bunkers.Any(b => b.Contains(p))) return Lie.Bunker;
        if (Greens.Any(g => g.Contains(p))) return Lie.Green;
        if (Greens.Any(g => Within(g, p, FringeWidth))) return Lie.Fringe;
        if (p.DistanceTo(Tee) <= TeeBoxRadius || Tees.Any(t => t.Contains(p))) return Lie.Tee;
        if (CartPaths.Any(c => c.Contains(p))) return Lie.CartPath;
        if (Fairways.Any(f => f is not Strip && f.Contains(p))) return Lie.Fairway;
        // (A fairway generated along the hole's line where the map has none, a strip, is a guess: the sea knows better.)
        if (Sea != null && Sea.Covers(p)) return Lie.Water;
        if (Fairways.Any(f => f is Strip && f.Contains(p))) return Lie.Fairway;
        var mapped = NativeGround.Grass;
        if (NativeAreas.Count > 0)
            foreach (var area in NativeAreas)
                if (area.Shape.Contains(p)) { mapped = area.Kind; break; }
        if (mapped is NativeGround.Sand or NativeGround.Marsh) return LieOf(mapped);
        if (InFirstCut(p)) return Lie.Rough;
        // (The beach the map doesn't draw, between the sea and the dunes: SeaSheet.IsBeach.)
        if (Sea != null && Sea.IsBeach(p)) return Lie.Waste;
        if (mapped != NativeGround.Grass && !(Turf.Count > 0 && Turf.Any(t => t.Contains(p)))) return LieOf(mapped);
        return OnTurf(p) ? Lie.DeepRough : LieOf(Native);
    }

    private bool InFirstCut(P2 p) =>
        p.DistanceTo(Tee) <= TeeBoxRadius + FirstCutWidth
        || Fairways.Any(f => Within(f, p, FirstCutWidth)) || Tees.Any(t => Within(t, p, FirstCutWidth))
        || Greens.Any(g => Within(g, p, FringeWidth + FirstCutWidth));

    /// <summary>
    /// True if <paramref name="p"/> is inside <paramref name="shape"/> grown by <paramref name="margin"/> world units, the same
    /// growth the renderer uses (ellipses grow both radii; polygons and strips by distance from the edge).
    /// </summary>
    public static bool Within(Shape shape, P2 p, double margin) => shape switch
    {
        Ellipse e => (e with { RadiusX = e.RadiusX + margin, RadiusZ = e.RadiusZ + margin }).Contains(p),
        _ => shape.IsNear(p, margin),
    };

    /// <summary>Playing length along the hole line, or via the tee aim point when there is none.</summary>
    public double LengthYards => (Route != null ? OsmCourse.Length(Route) : Tee.DistanceTo(TeeAim) + TeeAim.DistanceTo(Pin)) * Units.WorldToYards;

    private IEnumerable<Shape> PlayAreas => Fairways.Concat(Greens).Concat(Bunkers).Concat(Water).Concat(Tees).Concat(CartPaths);

    /// <summary>Distance to the nearest mown/playing area (used to keep scenery off the hole).</summary>
    public double DistanceToPlayArea(P2 p) =>
        PlayAreas.Select(s => s.DistanceTo(p)).Append(p.DistanceTo(Tee) - TeeBoxRadius).Min();

    /// <summary>Faster than <see cref="DistanceToPlayArea"/> when only "is it within this margin" matters.</summary>
    public bool IsNearPlayArea(P2 p, double margin) =>
        p.DistanceTo(Tee) - TeeBoxRadius <= margin || PlayAreas.Any(s => s.IsNear(p, margin));
}

/// <summary>
/// The game's length unit is the world unit: positions, distances, heights and speeds (per second) inside the course,
/// physics and 3D scene code are all in world units. Players only ever see yards, feet and inches (and mph), so
/// conversions happen at the edges, through these constants.
/// </summary>
public static class Units
{
    public const double WorldToYards = 1.0936133, YardsToWorld = 0.9144, FeetToWorld = 0.3048, WorldToFeet = 1 / FeetToWorld;
    /// <summary>World units per second to miles per hour (monitors report speeds in world units per second; shots are shown in mph).</summary>
    public const double WorldSpeedToMph = 2.2369362920544;
}
