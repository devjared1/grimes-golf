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
    private static StandardMaterial3D Wall => _wall ??= new() { AlbedoColor = new Color(0.80f, 0.76f, 0.66f), Roughness = 0.9f };
    private static StandardMaterial3D Roof => _roof ??= new() { AlbedoColor = new Color(0.23f, 0.21f, 0.20f), Roughness = 0.85f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };   // (both sides: in a footprint's inside corners the roof folds back on itself)
    private static StandardMaterial3D Trim => _trim ??= new() { AlbedoColor = new Color(0.50f, 0.48f, 0.45f), Roughness = 0.9f };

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

    /// <summary>
    /// A building on its mapped footprint: walls straight up from the outline and a hipped roof whose ridge runs the
    /// long way. Its floor is level at the highest ground under it, and the walls go down past the lowest.
    /// </summary>
    public static Node3D Building(Polygon footprint, Func<P2, float> groundAt)
    {
        var pts = footprint.Points.ToList();
        // Counter-clockwise seen from above in Godot's x,z: then each wall's outward side is known.
        double area = 0;
        for (int i = 0; i < pts.Count; i++) { var a = pts[i]; var b = pts[(i + 1) % pts.Count]; area += a.Z * -b.X - b.Z * -a.X; }
        if (area < 0) pts.Reverse();

        // The ground under the walls, sampled along them: the floor is level with its highest point, and the footing
        // goes down past its lowest.
        var under = new List<float>();
        for (int i = 0; i < pts.Count; i++)
        {
            P2 a = pts[i], b = pts[(i + 1) % pts.Count];
            int steps = Math.Max(1, (int)(a.DistanceTo(b) / 2));
            for (int s = 0; s < steps; s++) under.Add(groundAt(a + (b - a) * ((double)s / steps)));
        }
        float low = under.Min(), floor = under.Max();
        var box = footprint.Box;
        double longX = box.Max.X - box.Min.X, longZ = box.Max.Z - box.Min.Z;
        float narrow = (float)Math.Min(longX, longZ);
        // A shed is a storey; anything the size of a clubhouse a tall one.
        float eave = floor + (longX * longZ > 250 ? 4.2f : 3.0f);
        float ridgeUp = eave + Mathf.Clamp(narrow * 0.28f, 1.2f, 4.5f);
        // The ridge: along the longer side, as much shorter than it as the building is wide (a hip at each end).
        var mid = box.Center;
        double half = Math.Max(0, (Math.Max(longX, longZ) - narrow) / 2);
        P2 r0 = longX >= longZ ? new P2(mid.X - half, mid.Z) : new P2(mid.X, mid.Z - half);
        P2 r1 = longX >= longZ ? new P2(mid.X + half, mid.Z) : new P2(mid.X, mid.Z + half);
        Vector3 Ridge(P2 p)
        {
            var d = r1 - r0;
            double len2 = d.X * d.X + d.Z * d.Z;
            double t = len2 < 1e-6 ? 0 : Math.Clamp(((p.X - r0.X) * d.X + (p.Z - r0.Z) * d.Z) / len2, 0, 1);
            return Scenery.ToGodot(r0 + d * t, ridgeUp);
        }

        var walls = new SurfaceTool(); walls.Begin(Mesh.PrimitiveType.Triangles);
        var trim = new SurfaceTool(); trim.Begin(Mesh.PrimitiveType.Triangles);
        var roof = new SurfaceTool(); roof.Begin(Mesh.PrimitiveType.Triangles);
        void Quad(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            var n = (b - a).Cross(d - a);
            if (n.LengthSquared() < 1e-8f) n = (c - b).Cross(d - b);
            // (Godot's front faces wind clockwise, so the side that's drawn is the one this cross product points away from.)
            n = -n.Normalized();
            foreach (var v in new[] { a, b, c, a, c, d }) { st.SetNormal(n); st.AddVertex(v); }
        }
        const float Overhang = 0.45f, Base = 0.25f;
        for (int i = 0; i < pts.Count; i++)
        {
            P2 a = pts[i], b = pts[(i + 1) % pts.Count];
            Vector3 a0 = Scenery.ToGodot(a, low - 0.4f), b0 = Scenery.ToGodot(b, low - 0.4f);
            Vector3 aBase = Scenery.ToGodot(a, floor + Base), bBase = Scenery.ToGodot(b, floor + Base);
            Vector3 a1 = Scenery.ToGodot(a, eave), b1 = Scenery.ToGodot(b, eave);
            // A darker footing, then the wall.
            Quad(trim, a0, b0, bBase, aBase);
            Quad(walls, aBase, bBase, b1, a1);
            // The roof runs from a little outside and below the wall's top up to the ridge.
            var outward = (b1 - a1).Cross(Vector3.Up).Normalized() * -1;
            Vector3 drop = outward * Overhang + Vector3.Down * 0.2f;
            Quad(roof, a1 + drop, b1 + drop, Ridge(b), Ridge(a));
            Quad(trim, a1, b1, b1 + drop, a1 + drop);   // the soffit under the overhang
        }
        var building = new Node3D();
        foreach (var (st, m) in new[] { (walls, (Material)Wall), (trim, Trim), (roof, Roof) })
        {
            // (Only the outside is drawn, so light getting in under the eaves never shows; both sides shade the ground.)
            building.AddChild(new MeshInstance3D { Mesh = st.Commit(), MaterialOverride = m, CastShadow = GeometryInstance3D.ShadowCastingSetting.DoubleSided });
        }
        return building;
    }
}
