using Godot;
using GrimesGolf.Core.Course;

namespace GrimesGolf.Game;

/// <summary>
/// The furniture of a course, modeled in code: a bench and a ball washer for each tee, and plain buildings raised
/// from their mapped footprints (the clubhouse, a cart barn). The tee's furniture is scenery (<see cref="CourseProps"/>
/// keeps it off the line of play); the buildings are drawn as <see cref="BuildingShape"/> says, which is where a ball
/// meets them (<see cref="BuildingField"/>).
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
    /// walls straight up from the outline, and a roof, flat with a parapet or hipped, as <see cref="BuildingShape"/>
    /// works them out (the floor level at the highest ground under it, the walls to the measured eave or a guessed one).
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
        // Its floor, walls and roof (Core's: a ball meets the building where it's drawn).
        if (BuildingShape.Of(building, p => groundAt(p)) is not { } shape) return false;
        var footprint = building.Footprint;
        var pts = footprint.Points.ToList();
        // Counter-clockwise seen from above in Godot's x,z: then each wall's outward side is known.
        double area = 0;
        for (int i = 0; i < pts.Count; i++) { var a = pts[i]; var b = pts[(i + 1) % pts.Count]; area += a.Z * -b.X - b.Z * -a.X; }
        if (Math.Abs(area) < 1e-3) return false;
        if (area < 0) pts.Reverse();

        float low = (float)shape.Low, floor = (float)shape.Floor, eave = (float)shape.Eave, ridgeUp = (float)shape.Ridge;
        bool flat = shape.Flat;
        Vector3 Ridge(P2 p) => Scenery.ToGodot(shape.RidgeNearest(p), ridgeUp);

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
        // Where the roof's edge comes to at each corner: out from both its walls by the overhang (a miter, kept short at a
        // sharp corner), so the roof's faces meet there with no gap between them.
        var eaves = new Vector3[pts.Count];
        for (int i = 0; i < pts.Count && !flat; i++)
        {
            Vector3 at = Scenery.ToGodot(pts[i], eave);
            Vector3 n0 = Outward(Scenery.ToGodot(pts[(i + pts.Count - 1) % pts.Count], eave), at), n1 = Outward(at, Scenery.ToGodot(pts[(i + 1) % pts.Count], eave));
            eaves[i] = at + (n0 + n1) * (Overhang / Math.Max(1 + n0.Dot(n1), 0.4f)) + Vector3.Down * 0.2f;
        }
        static Vector3 Outward(Vector3 from, Vector3 to) => (to - from).Cross(Vector3.Up).Normalized() * -1;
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
            Vector3 a2 = eaves[i], b2 = eaves[(i + 1) % pts.Count];
            Quad(roof, roofColor, a2, b2, Ridge(b), Ridge(a));
            Quad(trim, trimColor, a1, b1, b2, a2);   // the soffit under the overhang
        }
        if (flat)
        {
            // (The roof is drawn both sides, so which way its triangles wind doesn't matter; it faces up.)
            var outline = pts.Select(p => new Vector2((float)p.X, (float)p.Z)).ToArray();
            int[] tris = Geometry2D.TriangulatePolygon(outline);
            foreach (int k in tris) { roof.SetColor(roofColor); roof.SetNormal(Vector3.Up); roof.AddVertex(Scenery.ToGodot(pts[k], eave + (float)BuildingShape.FlatRoofLift)); }
        }
        return true;
    }
}
