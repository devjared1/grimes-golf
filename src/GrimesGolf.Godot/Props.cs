using Godot;
using GrimesGolf.Core.Course;

namespace GrimesGolf.Game;

/// <summary>
/// The furniture of a course, modeled in code: a bench and a ball washer for each tee, and plain buildings raised
/// from their mapped footprints (the clubhouse, a cart barn). All of it is scenery: nothing here stops a ball, and
/// <see cref="CourseProps"/> keeps the tee's furniture off the line of play.
/// </summary>
public static class Props
{
    private static StandardMaterial3D? _wood, _iron, _washer, _knob, _wall, _roof, _trim;
    private static StandardMaterial3D Wood => _wood ??= new() { AlbedoColor = new Color(0.42f, 0.27f, 0.15f), Roughness = 0.8f };
    private static StandardMaterial3D Iron => _iron ??= new() { AlbedoColor = new Color(0.08f, 0.09f, 0.08f), Roughness = 0.5f, Metallic = 0.6f };
    private static StandardMaterial3D WasherGreen => _washer ??= new() { AlbedoColor = new Color(0.06f, 0.24f, 0.12f), Roughness = 0.45f };
    private static StandardMaterial3D Knob => _knob ??= new() { AlbedoColor = new Color(0.75f, 0.1f, 0.08f), Roughness = 0.5f };
    // (The buildings' colors are their vertices': each building has its own wall and roof color.)
    private static StandardMaterial3D Wall => _wall ??= new() { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 0.9f };
    private static StandardMaterial3D Roof => _roof ??= new() { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 0.85f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };   // (both sides: in a footprint's inside corners the roof folds back on itself)
    private static StandardMaterial3D Trim => _trim ??= new() { AlbedoColor = new Color(0.50f, 0.48f, 0.45f), VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 0.9f };

    private static MeshInstance3D Box(Vector3 size, Vector3 at, Material m, Vector3 tilt = default) =>
        new() { Mesh = new BoxMesh { Size = size }, Position = at, Rotation = tilt, MaterialOverride = m };

    /// <summary>A park bench, 1.5 wu long: slats on two iron frames. It faces its own −Z; it stands on its origin.</summary>
    public static Node3D Bench()
    {
        var bench = new Node3D();
        for (int i = 0; i < 3; i++)
            bench.AddChild(Box(new Vector3(1.5f, 0.03f, 0.11f), new Vector3(0, 0.45f, -0.14f + i * 0.14f), Wood));
        for (int i = 0; i < 2; i++)
            bench.AddChild(Box(new Vector3(1.5f, 0.11f, 0.03f), new Vector3(0, 0.62f + i * 0.16f, 0.25f + i * 0.04f), Wood, new Vector3(-0.22f, 0, 0)));
        foreach (float x in new[] { -0.6f, 0.6f })
        {
            bench.AddChild(Box(new Vector3(0.04f, 0.45f, 0.04f), new Vector3(x, 0.225f, -0.17f), Iron));
            bench.AddChild(Box(new Vector3(0.04f, 0.88f, 0.04f), new Vector3(x, 0.44f, 0.24f), Iron, new Vector3(-0.1f, 0, 0)));
            bench.AddChild(Box(new Vector3(0.04f, 0.04f, 0.46f), new Vector3(x, 0.42f, 0.02f), Iron));
        }
        return bench;
    }

    /// <summary>A ball washer on its post, a little over waist high, with the knob you pump on top.</summary>
    public static Node3D BallWasher()
    {
        var washer = new Node3D();
        washer.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.03f, BottomRadius = 0.03f, Height = 0.95f, RadialSegments = 8, Rings = 1 },
            Position = new Vector3(0, 0.475f, 0), MaterialOverride = Iron,
        });
        washer.AddChild(Box(new Vector3(0.15f, 0.3f, 0.13f), new Vector3(0, 1.08f, 0), WasherGreen));
        washer.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.012f, BottomRadius = 0.012f, Height = 0.12f, RadialSegments = 6, Rings = 1 },
            Position = new Vector3(0, 1.29f, 0), MaterialOverride = Iron,
        });
        washer.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.035f, Height = 0.07f, RadialSegments = 8, Rings = 4 }, Position = new Vector3(0, 1.36f, 0), MaterialOverride = Knob });
        return washer;
    }

    /// <summary>A building on its own: see <see cref="Buildings"/>.</summary>
    public static Node3D Building(CourseBuilding building, Func<P2, float> groundAt) => Buildings([building], groundAt);

    /// <summary>
    /// Buildings on their footprints, all in a few meshes a tile of the course (a course among houses has a thousand):
    /// walls straight up from the outline, and a roof. Each floor is level at the highest ground under it, and the walls
    /// go down past the lowest. Where the heights were measured (<see cref="CourseBuilding.Eave"/>, <see cref="CourseBuilding.Top"/>,
    /// above the ground round the building) the walls go up to the eave and the roof to the top: flat where the two are
    /// within <see cref="CourseBuilding.FlatWithin"/>, else hipped. Where they weren't, a shed is a storey, anything the
    /// size of a clubhouse a tall one, with a hipped roof. A hipped roof's ridge runs the footprint's long way.
    /// </summary>
    public static Node3D Buildings(IEnumerable<CourseBuilding> buildings, Func<P2, float> groundAt)
    {
        var root = new Node3D { Name = "Buildings" };
        foreach (var tile in buildings.GroupBy(b => (X: (int)Math.Floor(b.Footprint.Centroid.X / BuildingTile), Z: (int)Math.Floor(b.Footprint.Centroid.Z / BuildingTile))))
        {
            var walls = new SurfaceTool(); walls.Begin(Mesh.PrimitiveType.Triangles);
            var trim = new SurfaceTool(); trim.Begin(Mesh.PrimitiveType.Triangles);
            var roof = new SurfaceTool(); roof.Begin(Mesh.PrimitiveType.Triangles);
            int count = 0;
            foreach (var b in tile)
                if (AddBuilding(b, groundAt, walls, trim, roof)) count++;
            if (count == 0) continue;
            foreach (var (st, m) in new[] { (walls, (Material)Wall), (trim, Trim), (roof, Roof) })
            {
                // (Only the outside is drawn, so light getting in under the eaves never shows; both sides shade the ground.)
                root.AddChild(new MeshInstance3D { Mesh = st.Commit(), MaterialOverride = m, CastShadow = GeometryInstance3D.ShadowCastingSetting.DoubleSided });
            }
        }
        return root;
    }

    /// <summary>World units on a side of the squares the buildings are put into meshes by (so those out of view aren't drawn).</summary>
    private const double BuildingTile = 250;

    /// <summary>Lowest a measured wall is drawn above the floor (wu): the lidar's eave on a slope can be below the floor's high side.</summary>
    private const float LowestWall = 2.2f;

    /// <summary>Wall and roof colors, one of each for a building (the same every time): houses aren't all painted alike.</summary>
    private static readonly Color[] WallColors =
    [
        new(0.80f, 0.76f, 0.66f), new(0.88f, 0.86f, 0.80f), new(0.72f, 0.66f, 0.56f), new(0.66f, 0.66f, 0.64f), new(0.78f, 0.70f, 0.62f), new(0.86f, 0.82f, 0.72f),
    ];
    private static readonly Color[] RoofColors =
    [
        new(0.23f, 0.21f, 0.20f), new(0.30f, 0.28f, 0.27f), new(0.36f, 0.25f, 0.20f), new(0.19f, 0.20f, 0.22f), new(0.40f, 0.38f, 0.34f),
    ];

    private static bool AddBuilding(CourseBuilding building, Func<P2, float> groundAt, SurfaceTool walls, SurfaceTool trim, SurfaceTool roof)
    {
        var footprint = building.Footprint;
        var pts = footprint.Points.ToList();
        if (pts.Count < 3) return false;
        // Counter-clockwise seen from above in Godot's x,z: then each wall's outward side is known.
        double area = 0;
        for (int i = 0; i < pts.Count; i++) { var a = pts[i]; var b = pts[(i + 1) % pts.Count]; area += a.Z * -b.X - b.Z * -a.X; }
        if (Math.Abs(area) < 1e-3) return false;
        if (area < 0) pts.Reverse();

        // The ground under the walls, sampled along them: the floor is level with its highest point, and the footing
        // goes down past its lowest. The measured heights are from the ground round the building: the middle of these.
        var under = new List<float>();
        for (int i = 0; i < pts.Count; i++)
        {
            P2 a = pts[i], b = pts[(i + 1) % pts.Count];
            int steps = Math.Max(1, (int)(a.DistanceTo(b) / 2));
            for (int s = 0; s < steps; s++) under.Add(groundAt(a + (b - a) * ((double)s / steps)));
        }
        under.Sort();
        float low = under[0], floor = under[^1], ground = under[under.Count / 2];

        // The footprint's own long way (the smallest rectangle round it, any way round), for the ridge.
        var (along, across, u0, u1, v0, v1) = Frame(pts);
        double length = u1 - u0, width = v1 - v0;
        float narrow = (float)Math.Min(length, width);

        float eave, ridgeUp;
        bool flat = building.FlatRoof;
        if (building.Eave is { } measuredEave)
        {
            eave = Math.Max(ground + (float)measuredEave, floor + LowestWall);
            float rise = building.Top is { } top ? ground + (float)top - eave : Mathf.Clamp(narrow * 0.28f, 1.2f, 4.5f);
            // (A chimney or a tower in the top is no ridge: the roof's pitch is kept to what a roof that wide could have.)
            ridgeUp = eave + Mathf.Clamp(rise, 0.6f, Math.Max(0.6f, narrow * 0.6f));
        }
        else
        {
            eave = floor + ((footprint.Box.Max.X - footprint.Box.Min.X) * (footprint.Box.Max.Z - footprint.Box.Min.Z) > 250 ? 4.2f : 3.0f);
            ridgeUp = eave + Mathf.Clamp(narrow * 0.28f, 1.2f, 4.5f);
            if (building.Top is { } top) ridgeUp = Math.Max(ridgeUp, ground + (float)top);
        }
        if (flat) eave = Math.Max(eave, ground + (float)building.Top!.Value);

        // The ridge: along the longer side, as much shorter than it as the building is wide (a hip at each end).
        bool longU = length >= width;
        double half = Math.Max(0, (Math.Max(length, width) - narrow) / 2), mu = (u0 + u1) / 2, mv = (v0 + v1) / 2;
        P2 At(double u, double v) => along * u + across * v;
        P2 r0 = longU ? At(mu - half, mv) : At(mu, mv - half);
        P2 r1 = longU ? At(mu + half, mv) : At(mu, mv + half);
        Vector3 Ridge(P2 p)
        {
            var d = r1 - r0;
            double len2 = d.X * d.X + d.Z * d.Z;
            double t = len2 < 1e-6 ? 0 : Math.Clamp(((p.X - r0.X) * d.X + (p.Z - r0.Z) * d.Z) / len2, 0, 1);
            return Scenery.ToGodot(r0 + d * t, ridgeUp);
        }

        // Its colors: from where it is, so they're the same every time.
        var c = footprint.Centroid;
        uint hash = (uint)((int)Math.Floor(c.X) * 73856093 ^ (int)Math.Floor(c.Z) * 19349663);
        Color wallColor = WallColors[hash % WallColors.Length], roofColor = RoofColors[(hash / 7) % RoofColors.Length];

        void Quad(SurfaceTool st, Color color, Vector3 a, Vector3 b, Vector3 cc, Vector3 d)
        {
            var n = (b - a).Cross(d - a);
            if (n.LengthSquared() < 1e-8f) n = (cc - b).Cross(d - b);
            // (Godot's front faces wind clockwise, so the side that's drawn is the one this cross product points away from.)
            n = -n.Normalized();
            foreach (var v in new[] { a, b, cc, a, cc, d }) { st.SetColor(color); st.SetNormal(n); st.AddVertex(v); }
        }
        const float Overhang = 0.45f, Base = 0.25f, Parapet = 0.35f;
        var trimColor = Colors.White;
        for (int i = 0; i < pts.Count; i++)
        {
            P2 a = pts[i], b = pts[(i + 1) % pts.Count];
            Vector3 a0 = Scenery.ToGodot(a, low - 0.4f), b0 = Scenery.ToGodot(b, low - 0.4f);
            Vector3 aBase = Scenery.ToGodot(a, floor + Base), bBase = Scenery.ToGodot(b, floor + Base);
            Vector3 a1 = Scenery.ToGodot(a, eave), b1 = Scenery.ToGodot(b, eave);
            // A darker footing, then the wall.
            Quad(trim, trimColor, a0, b0, bBase, aBase);
            Quad(walls, wallColor, aBase, bBase, b1, a1);
            if (flat)
            {
                // A flat roof: a low parapet round it.
                Quad(trim, trimColor, a1, b1, b1 + Vector3.Up * Parapet, a1 + Vector3.Up * Parapet);
                continue;
            }
            // The roof runs from a little outside and below the wall's top up to the ridge.
            var outward = (b1 - a1).Cross(Vector3.Up).Normalized() * -1;
            Vector3 drop = outward * Overhang + Vector3.Down * 0.2f;
            Quad(roof, roofColor, a1 + drop, b1 + drop, Ridge(b), Ridge(a));
            Quad(trim, trimColor, a1, b1, b1 + drop, a1 + drop);   // the soffit under the overhang
        }
        if (flat)
        {
            // (The roof is drawn both sides, so which way its triangles wind doesn't matter; it faces up.)
            var outline = pts.Select(p => new Vector2((float)p.X, (float)p.Z)).ToArray();
            int[] tris = Geometry2D.TriangulatePolygon(outline);
            foreach (int k in tris) { roof.SetColor(roofColor); roof.SetNormal(Vector3.Up); roof.AddVertex(Scenery.ToGodot(pts[k], eave + 0.05f)); }
        }
        return true;
    }

    /// <summary>
    /// The smallest rectangle round the points, any way round: the direction of its first side (a unit vector), the one
    /// square to it, and the rectangle's extent along each.
    /// </summary>
    private static (P2 Along, P2 Across, double U0, double U1, double V0, double V1) Frame(List<P2> pts)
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
