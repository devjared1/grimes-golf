using Godot;
using GrimesGolf.Core.Course;

namespace GrimesGolf.Game;

/// <summary>
/// The prop library (docs/regional-scenery-plan.md, 2.2), modeled in code like <see cref="Props"/>: grandstands in any
/// size, a hospitality tent, a leaderboard, a TV tower, rope lines with stakes, a lighthouse, a windmill and a covered
/// bridge, placed where a course's landmarks say (<see cref="LandmarkProps"/>). Their sizes and solid parts are
/// <see cref="PropShapes"/>', which <see cref="PropField"/> flies balls into, so a ball meets a prop where it's seen.
/// Nothing carries a real name, logo or sign: the leaderboard's rows are blank. Spectators (<see cref="Crowd"/>) fill
/// the props marked with a crowd.
/// </summary>
public static class PropLibrary
{
    /// <summary>Builds the course's props under <paramref name="parent"/>; returns their crowds, or null if none has one.</summary>
    public static Crowds? Add(Node3D parent, Course course, Func<P2, float> groundAt)
    {
        var props = LandmarkProps.Of(course);
        if (props.Count == 0) return null;
        var crowds = new List<Crowd>();
        foreach (var p in props)
        {
            var (floor, low) = PropShapes.Footing(p, q => groundAt(q));
            var node = new Node3D
            {
                Name = $"Prop{p.Kind}",
                Position = Scenery.ToGodot(p.At, (float)floor),
                // (A course heading f looks along Godot's (sin f, 0, −cos f): each prop is built facing its own −Z, its right +X.)
                Rotation = new Vector3(0, (float)-p.Facing, 0),
            };
            float down = (float)(low - floor) - 0.35f;
            var spots = Build(node, p, down);
            parent.AddChild(node);
            if (p.Crowd && spots.Count > 0)
            {
                var crowd = new Crowd(p, spots);
                node.AddChild(crowd);
                crowds.Add(crowd);
            }
        }
        if (crowds.Count == 0) return null;
        var all = new Crowds(crowds);
        parent.AddChild(all);
        return all;
    }

    /// <summary>Builds one prop into <paramref name="node"/> (its own axes; <paramref name="down"/> is how far below its floor the ground goes); returns where its spectators go.</summary>
    private static List<Crowd.Spot> Build(Node3D node, PlacedProp p, float down)
    {
        var b = new Builder();
        var spots = new List<Crowd.Spot>();
        switch (p.Kind)
        {
            case PropKind.Grandstand: Grandstand(b, p, down, spots); break;
            case PropKind.Tent: Tent(b, down, spots); break;
            case PropKind.Leaderboard: Leaderboard(b, node, down); break;
            case PropKind.TvTower: TvTower(b, down); break;
            case PropKind.RopeLine: RopeLine(b, p, spots); break;
            case PropKind.Lighthouse: Lighthouse(b, down, p.White, (float)PropShapes.LighthouseTower(p)); break;
            case PropKind.Windmill: Windmill(b, node, down); break;
            case PropKind.CoveredBridge: CoveredBridge(b, down); break;
        }
        b.Commit(node);
        return spots;
    }

    // ---- materials ---------------------------------------------------------------------------------------------

    private static readonly Dictionary<string, StandardMaterial3D> _materials = new();

    private static StandardMaterial3D M(string name) => _materials.TryGetValue(name, out var m) ? m : _materials[name] = name switch
    {
        "scaffold" => new() { AlbedoColor = new Color(0.60f, 0.61f, 0.62f), Metallic = 0.55f, Roughness = 0.45f },
        "plank" => new() { AlbedoColor = new Color(0.50f, 0.51f, 0.52f), Metallic = 0.4f, Roughness = 0.55f },
        "bench" => new() { AlbedoColor = new Color(0.78f, 0.79f, 0.80f), Metallic = 0.45f, Roughness = 0.4f },
        "panel" => new() { AlbedoColor = new Color(0.05f, 0.20f, 0.12f), Roughness = 0.75f },
        "trim" => new() { AlbedoColor = new Color(0.90f, 0.90f, 0.86f), Roughness = 0.7f },
        "canvas" => new() { AlbedoColor = new Color(0.94f, 0.94f, 0.91f), Roughness = 0.85f, CullMode = BaseMaterial3D.CullModeEnum.Disabled },
        "board" => new() { AlbedoColor = new Color(0.03f, 0.16f, 0.09f), Roughness = 0.7f },
        "slot" => new() { AlbedoColor = new Color(0.92f, 0.92f, 0.90f), Roughness = 0.6f },
        "under" => new() { AlbedoColor = new Color(0.78f, 0.10f, 0.08f), Roughness = 0.6f },
        "over" => new() { AlbedoColor = new Color(0.08f, 0.08f, 0.09f), Roughness = 0.6f },
        "booth" => new() { AlbedoColor = new Color(0.22f, 0.23f, 0.25f), Roughness = 0.6f },
        "glass" => new() { AlbedoColor = new Color(0.05f, 0.07f, 0.09f), Metallic = 0.3f, Roughness = 0.1f },
        "lantern" => new() { AlbedoColor = new Color(0.95f, 0.88f, 0.6f), EmissionEnabled = true, Emission = new Color(1f, 0.85f, 0.45f), EmissionEnergyMultiplier = 1.2f },
        "white" => new() { AlbedoColor = new Color(0.93f, 0.92f, 0.89f), Roughness = 0.8f },
        "red" => new() { AlbedoColor = new Color(0.68f, 0.10f, 0.08f), Roughness = 0.75f },
        "barn" => new() { AlbedoColor = new Color(0.48f, 0.11f, 0.08f), Roughness = 0.9f },
        "roof" => new() { AlbedoColor = new Color(0.17f, 0.16f, 0.16f), Roughness = 0.85f, CullMode = BaseMaterial3D.CullModeEnum.Disabled },
        "stone" => new() { AlbedoColor = new Color(0.44f, 0.42f, 0.39f), Roughness = 0.95f },
        "wood" => new() { AlbedoColor = new Color(0.40f, 0.29f, 0.18f), Roughness = 0.85f },
        "shingle" => new() { AlbedoColor = new Color(0.35f, 0.32f, 0.29f), Roughness = 0.9f },
        "sail" => new() { AlbedoColor = new Color(0.88f, 0.85f, 0.78f), Roughness = 0.9f, CullMode = BaseMaterial3D.CullModeEnum.Disabled },
        "stake" => new() { AlbedoColor = new Color(0.92f, 0.92f, 0.9f), Roughness = 0.7f },
        "rope" => new() { AlbedoColor = new Color(0.92f, 0.78f, 0.18f), Roughness = 0.8f },
        "dark" => new() { AlbedoColor = new Color(0.10f, 0.10f, 0.11f), Roughness = 0.6f },
        _ => new() { AlbedoColor = new Color(1, 0, 1) },
    };

    /// <summary>Gathers boxes and cylinders by material, then makes one mesh of each.</summary>
    private sealed class Builder
    {
        private readonly Dictionary<string, SurfaceTool> _tools = new();

        private SurfaceTool Tool(string material)
        {
            if (_tools.TryGetValue(material, out var st)) return st;
            st = new SurfaceTool();
            st.Begin(Mesh.PrimitiveType.Triangles);
            return _tools[material] = st;
        }

        /// <summary>A triangle seen from the side its corners wind clockwise from (Godot's front face).</summary>
        public void Tri(string material, Vector3 a, Vector3 b, Vector3 c)
        {
            var st = Tool(material);
            var n = (b - a).Cross(c - a);
            if (n.LengthSquared() < 1e-12f) return;
            n = -n.Normalized();
            foreach (var v in new[] { a, b, c }) { st.SetNormal(n); st.AddVertex(v); }
        }

        /// <summary>A four-cornered face, seen from the side <paramref name="toward"/> points to.</summary>
        public void Quad(string material, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 toward)
        {
            var n = (b - a).Cross(d - a);
            if (n.Dot(toward) > 0) (b, d) = (d, b);
            Tri(material, a, b, c);
            Tri(material, a, c, d);
        }

        /// <summary>A box of <paramref name="size"/> round <paramref name="center"/>, turned by <paramref name="turn"/> (none if null).</summary>
        public void Box(string material, Vector3 center, Vector3 size, Basis? turn = null)
        {
            var basis = turn ?? Basis.Identity;
            var h = size / 2;
            Vector3 P(float x, float y, float z) => center + basis * new Vector3(x * h.X, y * h.Y, z * h.Z);
            foreach (var (axis, sign) in new[] { (0, 1f), (0, -1f), (1, 1f), (1, -1f), (2, 1f), (2, -1f) })
            {
                Vector3 n = axis == 0 ? new(sign, 0, 0) : axis == 1 ? new(0, sign, 0) : new(0, 0, sign);
                Vector3 u = axis == 0 ? new(0, 1, 0) : axis == 1 ? new(0, 0, 1) : new(1, 0, 0);
                Vector3 v = n.Cross(u);
                Vector3 C(float a, float c) { var q = n + u * a + v * c; return P(q.X, q.Y, q.Z); }
                Quad(material, C(-1, -1), C(1, -1), C(1, 1), C(-1, 1), basis * n);
            }
        }

        /// <summary>A beam from <paramref name="a"/> to <paramref name="b"/>, <paramref name="thick"/> square.</summary>
        public void Beam(string material, Vector3 a, Vector3 b, float thick)
        {
            var along = b - a;
            float length = along.Length();
            if (length < 1e-4f) return;
            var y = along / length;
            var x = Mathf.Abs(y.Dot(Vector3.Up)) > 0.95f ? Vector3.Right : y.Cross(Vector3.Up).Normalized();
            var z = x.Cross(y);
            Box(material, (a + b) / 2, new Vector3(thick, length, thick), new Basis(x, y, z));
        }

        /// <summary>An upright cylinder (or cone) standing on <paramref name="foot"/>, with its top closed.</summary>
        public void Cylinder(string material, Vector3 foot, float bottom, float top, float height, int sides = 16, bool cap = true)
        {
            for (int i = 0; i < sides; i++)
            {
                float a0 = Mathf.Tau * i / sides, a1 = Mathf.Tau * (i + 1) / sides;
                Vector3 d0 = new(Mathf.Cos(a0), 0, Mathf.Sin(a0)), d1 = new(Mathf.Cos(a1), 0, Mathf.Sin(a1));
                var mid = (d0 + d1).Normalized();
                Quad(material, foot + d0 * bottom, foot + d1 * bottom, foot + d1 * top + Vector3.Up * height, foot + d0 * top + Vector3.Up * height, mid);
                if (cap && top > 0) Tri(material, foot + Vector3.Up * height, foot + d0 * top + Vector3.Up * height, foot + d1 * top + Vector3.Up * height);
            }
        }

        public void Commit(Node3D node)
        {
            foreach (var (material, st) in _tools)
                node.AddChild(new MeshInstance3D
                {
                    Mesh = st.Commit(), MaterialOverride = M(material),
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.On, VisibilityRangeEnd = 2500,
                });
        }
    }

    // ---- grandstand ----------------------------------------------------------------------------------------------

    /// <summary>
    /// Tiered benches on a scaffold frame: a floor and a bench for each row, closed risers between them, a skirt across
    /// the front, rails along the sides and the back, and the frame under it all open to be seen from behind. Its
    /// front (its −Z) is the first row; each row behind is a step higher.
    /// </summary>
    private static void Grandstand(Builder b, PlacedProp p, float down, List<Crowd.Spot> spots)
    {
        var (rows, perRow) = PropShapes.Seating(p.Seats);
        var (width, depth) = PropShapes.StandSize(p.Seats);
        float w = (float)width, d = (float)depth, rd = (float)PropShapes.RowDepth, z0 = -d / 2, half = w / 2;
        float Floor(int r) => (float)PropShapes.RowFloor(r);
        float seat = (float)PropShapes.SeatHeight;
        float top = Floor(rows - 1);

        // The skirt across the front, with a white line along its top.
        b.Box("panel", new Vector3(0, (down + Floor(0)) / 2, z0 - 0.03f), new Vector3(w, Floor(0) - down, 0.05f));
        b.Box("trim", new Vector3(0, Floor(0) - 0.06f, z0 - 0.06f), new Vector3(w, 0.08f, 0.02f));
        for (int r = 0; r < rows; r++)
        {
            float zf = z0 + r * rd;
            b.Box("plank", new Vector3(0, Floor(r) - 0.03f, zf + rd / 2), new Vector3(w, 0.06f, rd));
            if (r > 0) b.Box("panel", new Vector3(0, (Floor(r - 1) + Floor(r)) / 2, zf), new Vector3(w, (float)PropShapes.Rise, 0.04f));
            b.Box("bench", new Vector3(0, Floor(r) + seat - 0.03f, zf + rd * 0.74f), new Vector3(w - 0.5f, 0.06f, 0.3f));
            // Its legs, every couple of meters.
            for (float x = -half + 0.5f; x <= half - 0.4f; x += 2.2f)
                b.Box("scaffold", new Vector3(x, Floor(r) + seat / 2, zf + rd * 0.74f), new Vector3(0.04f, seat - 0.06f, 0.2f));
            // The side rails, a step at a time.
            foreach (float side in new[] { -1f, 1f })
            {
                b.Box("scaffold", new Vector3(side * (half - 0.03f), Floor(r) + 1.0f, zf + rd / 2), new Vector3(0.05f, 0.05f, rd));
                b.Box("scaffold", new Vector3(side * (half - 0.03f), Floor(r) + 0.5f, zf), new Vector3(0.05f, 1.0f, 0.05f));
            }
        }
        // The walk behind the top row, and the rail along the back.
        float zb = z0 + rows * rd;
        b.Box("plank", new Vector3(0, top - 0.03f, (zb + d / 2) / 2), new Vector3(w, 0.06f, d / 2 - zb));
        b.Box("panel", new Vector3(0, top + 0.12f, d / 2 - 0.03f), new Vector3(w, 0.24f, 0.04f));
        foreach (float h in new[] { 0.55f, 1.05f })
            b.Box("scaffold", new Vector3(0, top + h, d / 2 - 0.03f), new Vector3(w, 0.05f, 0.05f));
        for (float x = -half; x <= half + 0.01f; x += w / Mathf.Max(1, Mathf.Round(w / 2.5f)))
            b.Box("scaffold", new Vector3(x, top + 0.53f, d / 2 - 0.03f), new Vector3(0.05f, 1.06f, 0.05f));

        // The scaffold underneath: standards at every bay and every other row, ties along and across, and a brace in each bay.
        int bays = Mathf.Max(1, Mathf.RoundToInt(w / 2.4f));
        var lines = new List<(float Z, float H)>();
        for (int r = 0; r < rows; r += 2) lines.Add((z0 + r * rd + 0.05f, Floor(r)));
        lines.Add((d / 2 - 0.05f, top));
        for (int i = 0; i <= bays; i++)
        {
            float x = -half + w * i / bays;
            foreach (var (z, h) in lines) b.Box("scaffold", new Vector3(x, (down + h) / 2, z), new Vector3(0.06f, h - down, 0.06f));
            for (int k = 0; k + 1 < lines.Count; k++)
            {
                if (i % 2 == 0) b.Beam("scaffold", new Vector3(x, 0.3f, lines[k].Z), new Vector3(x, Mathf.Min(lines[k].H, lines[k + 1].H) - 0.15f, lines[k + 1].Z), 0.05f);
            }
        }
        foreach (var (z, h) in lines)
        {
            b.Box("scaffold", new Vector3(0, Mathf.Max(down, 0) + 0.3f, z), new Vector3(w, 0.05f, 0.05f));
            if (h > 1.6f) b.Box("scaffold", new Vector3(0, h * 0.55f, z), new Vector3(w, 0.05f, 0.05f));
        }
        float back = d / 2 - 0.05f;
        for (int i = 0; i < bays; i++)
        {
            float x0 = -half + w * i / bays, x1 = -half + w * (i + 1) / bays;
            if (i % 2 == 1) (x0, x1) = (x1, x0);
            b.Beam("scaffold", new Vector3(x0, Mathf.Max(down, 0) + 0.1f, back), new Vector3(x1, top - 0.1f, back), 0.05f);
        }

        // The spectators: most seats taken, a few empty, each person facing the green with a slight turn of their own.
        var rng = new Random(Seed(p));
        for (int r = 0; r < rows; r++)
            for (int k = 0; k < perRow; k++)
            {
                if (rng.NextDouble() > 0.86) continue;
                float x = -half + 0.6f + (k + 0.5f) * (float)PropShapes.SeatWidth + (rng.NextSingle() - 0.5f) * 0.08f;
                float z = z0 + (r + 0.5f) * rd;
                spots.Add(new Crowd.Spot(new Vector3(x, Floor(r), z), (rng.NextSingle() - 0.5f) * 0.5f, true));
            }
    }

    /// <summary>A number from where a prop stands, so the same prop seats the same people every time.</summary>
    private static int Seed(PlacedProp p) => unchecked((int)Math.Round(p.At.X * 7.0) * 73856093 ^ (int)Math.Round(p.At.Z * 7.0) * 19349663);

    // ---- hospitality tent ---------------------------------------------------------------------------------------

    /// <summary>A white frame tent open along its front: a raised floor, walls at the back and sides, a peaked roof, and a few tables.</summary>
    private static void Tent(Builder b, float down, List<Crowd.Spot> spots)
    {
        float w = (float)PropShapes.TentWidth, d = (float)PropShapes.TentDepth, eave = (float)PropShapes.TentEave, peak = (float)PropShapes.TentPeak;
        float hw = w / 2, hd = d / 2, floor = 0.15f;
        b.Box("wood", new Vector3(0, (down + floor) / 2, 0), new Vector3(w, floor - down, d));
        b.Box("canvas", new Vector3(0, floor + (eave - floor) / 2, hd), new Vector3(w, eave - floor, 0.04f));
        foreach (float s in new[] { -1f, 1f }) b.Box("canvas", new Vector3(s * hw, floor + (eave - floor) / 2, 0), new Vector3(0.04f, eave - floor, d));
        // The roof: a ridge along its width, each slope from an eave.
        Vector3 fl = new(-hw - 0.15f, eave, -hd - 0.3f), fr = new(hw + 0.15f, eave, -hd - 0.3f), bl = new(-hw - 0.15f, eave, hd + 0.3f), br = new(hw + 0.15f, eave, hd + 0.3f);
        Vector3 rl = new(-hw - 0.15f, peak, 0), rr = new(hw + 0.15f, peak, 0);
        b.Quad("canvas", fl, fr, rr, rl, new Vector3(0, 1, -1));
        b.Quad("canvas", br, bl, rl, rr, new Vector3(0, 1, 1));
        foreach (float s in new[] { -1f, 1f })
            b.Tri("canvas", new Vector3(s * hw, eave, -hd), new Vector3(s * hw, eave, hd), new Vector3(s * hw, peak, 0));
        // A green band along the eaves, and the poles along the open front.
        b.Box("panel", new Vector3(0, eave - 0.15f, -hd - 0.3f), new Vector3(w + 0.3f, 0.3f, 0.03f));
        for (int i = 0; i <= 3; i++) b.Box("trim", new Vector3(-hw + w * i / 3, floor + (eave - floor) / 2, -hd), new Vector3(0.08f, eave - floor, 0.08f));
        foreach (float x in new[] { -3.5f, 0f, 3.5f })
        {
            b.Cylinder("canvas", new Vector3(x, floor + 0.72f, 1.2f), 0.6f, 0.6f, 0.05f, 12);
            b.Cylinder("dark", new Vector3(x, floor, 1.2f), 0.05f, 0.05f, 0.72f, 6, cap: false);
        }
        var rng = new Random(5);
        for (int i = 0; i < 18; i++)
        {
            float x = (rng.NextSingle() - 0.5f) * (w - 1.5f), z = -hd + 0.6f + rng.NextSingle() * (d - 1.6f);
            spots.Add(new Crowd.Spot(new Vector3(x, floor, z), (rng.NextSingle() - 0.5f) * 2.5f, false));
        }
    }

    // ---- leaderboard -------------------------------------------------------------------------------------------

    /// <summary>A big green board on a frame of its own, its header and rows of name slots and score tiles left blank.</summary>
    private static void Leaderboard(Builder b, Node3D node, float down)
    {
        float w = (float)PropShapes.BoardWidth, bottom = (float)PropShapes.BoardBottom, top = (float)PropShapes.BoardTop, h = top - bottom;
        b.Box("board", new Vector3(0, bottom + h / 2, 0), new Vector3(w, h, 0.4f));
        b.Box("trim", new Vector3(0, top + 0.05f, 0), new Vector3(w + 0.1f, 0.1f, 0.46f));
        foreach (float x in new[] { -w / 2 + 0.8f, w / 2 - 0.8f })
        {
            foreach (float z in new[] { -0.25f, 0.6f })
                b.Box("scaffold", new Vector3(x, (down + bottom) / 2, z), new Vector3(0.08f, bottom - down, 0.08f));
            b.Beam("scaffold", new Vector3(x, Mathf.Max(down, 0) + 0.1f, 0.6f), new Vector3(x, bottom + h * 0.7f, 0.2f), 0.07f);
        }
        float face = -0.21f;
        b.Box("dark", new Vector3(0, top - 0.5f, face), new Vector3(w - 0.4f, 0.7f, 0.02f));
        for (int row = 0; row < 9; row++)
        {
            float y = top - 1.15f - row * 0.38f;
            b.Box("slot", new Vector3(-1.3f, y, face), new Vector3(5.4f, 0.27f, 0.02f));
            for (int k = 0; k < 4; k++)
                b.Box(row < 4 || (row + k) % 3 == 0 ? "under" : "over", new Vector3(1.95f + k * 0.62f, y, face), new Vector3(0.48f, 0.27f, 0.02f));
        }
        node.AddChild(new Label3D
        {
            Text = "LEADERS", FontSize = 72, PixelSize = 0.0075f, OutlineSize = 0, Modulate = new Color(0.95f, 0.95f, 0.9f),
            Position = new Vector3(0, top - 0.5f, face - 0.02f), Rotation = new Vector3(0, Mathf.Pi, 0), DoubleSided = false, Shaded = true,
        });
    }

    // ---- TV tower ------------------------------------------------------------------------------------------------

    /// <summary>A scaffold tower with a camera booth on top: four standards tied and braced at each lift, a ladder up the back.</summary>
    private static void TvTower(Builder b, float down)
    {
        float s = (float)PropShapes.TowerSide / 2, h = (float)PropShapes.TowerHeight, hut = (float)PropShapes.TowerHut;
        foreach (float x in new[] { -s, s })
            foreach (float z in new[] { -s, s })
                b.Box("scaffold", new Vector3(x, (down + h) / 2, z), new Vector3(0.07f, h - down, 0.07f));
        int lifts = Mathf.RoundToInt(h / 2);
        for (int i = 0; i <= lifts; i++)
        {
            float y = Mathf.Max(down, 0) + 0.2f + (h - 0.2f) * i / lifts;
            foreach (float z in new[] { -s, s }) b.Box("scaffold", new Vector3(0, y, z), new Vector3(2 * s, 0.05f, 0.05f));
            foreach (float x in new[] { -s, s }) b.Box("scaffold", new Vector3(x, y, 0), new Vector3(0.05f, 0.05f, 2 * s));
            if (i == lifts) continue;
            float y1 = Mathf.Max(down, 0) + 0.2f + (h - 0.2f) * (i + 1) / lifts;
            float flip = i % 2 == 0 ? 1 : -1;
            foreach (float z in new[] { -s, s }) b.Beam("scaffold", new Vector3(-s * flip, y, z), new Vector3(s * flip, y1, z), 0.045f);
            foreach (float x in new[] { -s, s }) b.Beam("scaffold", new Vector3(x, y, -s * flip), new Vector3(x, y1, s * flip), 0.045f);
        }
        // The ladder up the back.
        foreach (float x in new[] { -0.25f, 0.25f }) b.Box("scaffold", new Vector3(x, (down + h) / 2, s + 0.12f), new Vector3(0.04f, h - down, 0.04f));
        for (float y = Mathf.Max(down, 0) + 0.3f; y < h; y += 0.3f) b.Box("scaffold", new Vector3(0, y, s + 0.12f), new Vector3(0.5f, 0.03f, 0.03f));
        // The platform, its rail, and the booth with a window toward the course and a camera out front.
        b.Box("plank", new Vector3(0, h, 0), new Vector3(2 * s + 0.6f, 0.15f, 2 * s + 0.6f));
        b.Box("booth", new Vector3(0, h + hut / 2, 0.25f), new Vector3(2 * s - 0.4f, hut, 2 * s - 0.9f));
        b.Box("glass", new Vector3(0, h + hut * 0.62f, 0.25f - (2 * s - 0.9f) / 2 - 0.01f), new Vector3(2 * s - 0.7f, hut * 0.38f, 0.02f));
        b.Box("roof", new Vector3(0, h + hut + 0.06f, 0.15f), new Vector3(2 * s + 0.2f, 0.12f, 2 * s));
        b.Box("scaffold", new Vector3(0, h + 1.0f, -s - 0.28f), new Vector3(2 * s + 0.6f, 0.05f, 0.05f));
        b.Box("dark", new Vector3(0.6f, h + 1.35f, -s - 0.05f), new Vector3(0.3f, 0.3f, 0.6f));
        b.Box("dark", new Vector3(0.6f, h + 0.7f, -s - 0.05f), new Vector3(0.06f, 1.2f, 0.06f));
    }

    // ---- rope line -------------------------------------------------------------------------------------------------

    /// <summary>Stakes in a line across its facing with a rope sagging between them; those watching stand behind it, a row or two deep.</summary>
    private static void RopeLine(Builder b, PlacedProp p, List<Crowd.Spot> spots)
    {
        float length = (float)PropShapes.RopeLength(p), half = length / 2, every = (float)PropShapes.StakeEvery;
        int spans = Mathf.Max(1, Mathf.RoundToInt(length / every));
        const float StakeTop = 0.95f;
        for (int i = 0; i <= spans; i++)
        {
            float x = -half + length * i / spans;
            b.Box("stake", new Vector3(x, StakeTop / 2 - 0.2f, 0), new Vector3(0.05f, StakeTop + 0.4f, 0.05f));
            if (i == spans) continue;
            // The rope hangs in a curve from stake to stake.
            float x1 = -half + length * (i + 1) / spans;
            const int Bits = 5;
            for (int k = 0; k < Bits; k++)
            {
                float t0 = (float)k / Bits, t1 = (float)(k + 1) / Bits;
                float y0 = StakeTop - 0.06f - 0.22f * 4 * t0 * (1 - t0), y1 = StakeTop - 0.06f - 0.22f * 4 * t1 * (1 - t1);
                b.Beam("rope", new Vector3(Mathf.Lerp(x, x1, t0), y0, 0), new Vector3(Mathf.Lerp(x, x1, t1), y1, 0), 0.025f);
            }
        }
        if (!p.Crowd) return;
        var rng = new Random(Seed(p));
        int people = Math.Max(1, p.Seats > 0 ? p.Seats : (int)(length / PropShapes.StandEvery));
        for (int i = 0; i < people; i++)
        {
            float x = -half + 0.3f + (length - 0.6f) * (i + 0.5f) / people + (rng.NextSingle() - 0.5f) * 0.3f;
            float z = 0.9f + rng.NextSingle() * 0.4f;
            spots.Add(new Crowd.Spot(new Vector3(x, 0, z), (rng.NextSingle() - 0.5f) * 0.8f, false));
            // A second row, here and there, looking between the shoulders of the first.
            if (rng.NextDouble() < 0.45) spots.Add(new Crowd.Spot(new Vector3(x + 0.35f, 0, z + 0.7f + rng.NextSingle() * 0.3f), (rng.NextSingle() - 0.5f) * 0.8f, false));
        }
    }

    // ---- lighthouse --------------------------------------------------------------------------------------------------

    /// <summary>A tapering tower in white and red bands (or all white) on a stone footing, a gallery round the top and a lit lantern under a dark dome.</summary>
    private static void Lighthouse(Builder b, float down, bool white, float h)
    {
        float r0 = (float)PropShapes.LighthouseBase, r1 = (float)PropShapes.LighthouseTop;
        b.Cylinder("stone", new Vector3(0, down, 0), r0 + 0.6f, r0 + 0.6f, 1.2f - down, 20);
        const int Bands = 6;
        for (int i = 0; i < Bands; i++)
        {
            float y0 = 1.2f + (h - 1.2f) * i / Bands, y1 = 1.2f + (h - 1.2f) * (i + 1) / Bands;
            float ra = Mathf.Lerp(r0, r1, (y0 - 1.2f) / (h - 1.2f)), rb = Mathf.Lerp(r0, r1, (y1 - 1.2f) / (h - 1.2f));
            b.Cylinder(i % 2 == 1 && !white ? "red" : "white", new Vector3(0, y0, 0), ra, rb, y1 - y0, 20, cap: false);
        }
        b.Box("dark", new Vector3(0, 1.2f + 1.1f, -r0 + 0.05f), new Vector3(1.0f, 2.2f, 0.2f));
        b.Cylinder("dark", new Vector3(0, h, 0), r1 + 0.9f, r1 + 0.9f, 0.25f, 20);
        for (int i = 0; i < 16; i++)
        {
            float a = Mathf.Tau * i / 16;
            b.Box("dark", new Vector3(Mathf.Cos(a) * (r1 + 0.8f), h + 0.6f, Mathf.Sin(a) * (r1 + 0.8f)), new Vector3(0.05f, 0.9f, 0.05f));
        }
        b.Cylinder("dark", new Vector3(0, h + 1.05f, 0), r1 + 0.85f, r1 + 0.85f, 0.05f, 20, cap: false);
        float lantern = (float)PropShapes.LanternHeight;
        b.Cylinder("lantern", new Vector3(0, h + 0.25f, 0), 1.3f, 1.3f, lantern - 0.6f, 12);
        b.Cylinder("dark", new Vector3(0, h + lantern - 0.35f, 0), 1.55f, 0.2f, 1.1f, 16);
        b.Cylinder("dark", new Vector3(0, h + lantern + 0.7f, 0), 0.08f, 0.02f, 0.8f, 6);
    }

    // ---- windmill ------------------------------------------------------------------------------------------------------

    /// <summary>A smock mill: a stone footing, an eight-sided shingled tower narrowing upward, a stage round it, a cap, and four latticed sails that turn slowly.</summary>
    private static void Windmill(Builder b, Node3D node, float down)
    {
        float r0 = (float)PropShapes.MillBase, r1 = (float)PropShapes.MillTop, h = (float)PropShapes.MillHeight;
        b.Cylinder("stone", new Vector3(0, down, 0), r0 + 0.4f, r0 + 0.4f, 1.6f - down, 8);
        b.Cylinder("shingle", new Vector3(0, 1.6f, 0), r0, r1, h - 1.6f, 8);
        b.Box("wood", new Vector3(0, 2.6f, -r0 - 0.25f), new Vector3(1.2f, 2.0f, 0.1f));
        // The stage, a gallery round the tower for reaching the sails.
        float stage = 4.2f, sr = Mathf.Lerp(r0, r1, (stage - 1.6f) / (h - 1.6f)) + 1.6f;
        b.Cylinder("wood", new Vector3(0, stage, 0), sr, sr, 0.18f, 8);
        for (int i = 0; i < 8; i++)
        {
            float a = Mathf.Tau * (i + 0.5f) / 8;
            b.Beam("wood", new Vector3(Mathf.Cos(a) * sr * 0.98f, stage, Mathf.Sin(a) * sr * 0.98f), new Vector3(Mathf.Cos(a) * (sr - 1.4f), stage - 1.4f, Mathf.Sin(a) * (sr - 1.4f)), 0.12f);
            b.Box("wood", new Vector3(Mathf.Cos(a) * sr * 0.97f, stage + 0.5f, Mathf.Sin(a) * sr * 0.97f), new Vector3(0.07f, 1.0f, 0.07f));
        }
        // The cap: a rounded hood the sails' shaft runs through.
        b.Cylinder("roof", new Vector3(0, h, 0), r1 + 0.3f, r1 * 0.5f, 1.6f, 12);
        b.Cylinder("roof", new Vector3(0, h + 1.6f, 0), r1 * 0.5f, 0.1f, 0.8f, 12);

        var sails = new Spinner { Position = new Vector3(0, h + 0.7f, -r1 - 0.9f), Speed = 0.45f };
        var s = new Builder();
        s.Box("dark", Vector3.Zero, new Vector3(0.7f, 0.7f, 0.8f));
        float reach = (float)PropShapes.SailLength;
        for (int k = 0; k < 4; k++)
        {
            var turn = new Basis(Vector3.Back, Mathf.Tau * k / 4 + 0.3f);
            // The whip from the hub, the lattice to one side of it, and the canvas half furled on the lattice.
            s.Box("wood", turn * new Vector3(0, reach / 2, 0), new Vector3(0.28f, reach, 0.22f), turn);
            for (float y = 1.6f; y <= reach; y += 0.75f)
                s.Box("wood", turn * new Vector3(0.95f, y, -0.05f), new Vector3(1.9f, 0.07f, 0.06f), turn);
            foreach (float x in new[] { 0.1f, 1.9f })
                s.Box("wood", turn * new Vector3(x, (1.6f + reach) / 2, -0.05f), new Vector3(0.07f, reach - 1.6f, 0.07f), turn);
            s.Box("sail", turn * new Vector3(0.95f, (2.4f + reach) / 2 + 1, -0.08f), new Vector3(1.75f, reach - 4.4f, 0.02f), turn);
        }
        s.Commit(sails);
        node.AddChild(sails);
    }

    // ---- covered bridge --------------------------------------------------------------------------------------------------

    /// <summary>A red covered bridge running along its facing: board walls with a light slot under the eaves, a shingled roof, gables over the portals, and stone abutments.</summary>
    private static void CoveredBridge(Builder b, float down)
    {
        float l = (float)PropShapes.BridgeLength, w = (float)PropShapes.BridgeWidth, wall = (float)PropShapes.BridgeWall, peak = (float)PropShapes.BridgePeak, deck = (float)PropShapes.BridgeDeck;
        float hl = l / 2, hw = w / 2, eave = deck + wall, ridge = deck + peak;
        b.Box("wood", new Vector3(0, deck - 0.15f, 0), new Vector3(w + 0.4f, 0.3f, l));
        foreach (float x in new[] { -hw + 0.4f, hw - 0.4f }) b.Box("dark", new Vector3(x, deck - 0.6f, 0), new Vector3(0.4f, 0.6f, l - 0.5f));
        foreach (float s in new[] { -1f, 1f })
        {
            b.Box("barn", new Vector3(s * hw, deck + wall / 2, 0), new Vector3(0.15f, wall, l));
            b.Box("dark", new Vector3(s * (hw + 0.08f), eave - 0.45f, 0), new Vector3(0.02f, 0.35f, l - 1.6f));
        }
        Vector3 Ea(float s, float z) => new(s * (hw + 0.45f), eave - 0.15f, z);
        Vector3 Ri(float z) => new(0, ridge, z);
        foreach (float s in new[] { -1f, 1f })
            b.Quad("roof", Ea(s, -hl - 0.4f), Ea(s, hl + 0.4f), Ri(hl + 0.4f), Ri(-hl - 0.4f), new Vector3(s, 1, 0));
        foreach (float z in new[] { -hl, hl })
        {
            float t = z < 0 ? -1 : 1;
            // The gable over each portal, and the beam the portal's top is.
            b.Tri("barn", new Vector3(-hw, eave, z), new Vector3(0, ridge - 0.05f, z), new Vector3(hw, eave, z));
            b.Tri("barn", new Vector3(hw, eave, z), new Vector3(0, ridge - 0.05f, z), new Vector3(-hw, eave, z));
            b.Box("barn", new Vector3(0, eave - 0.3f, z), new Vector3(w, 0.6f, 0.15f));
            b.Box("stone", new Vector3(0, (down + deck - 0.3f) / 2, z - t * 0.2f), new Vector3(w + 1.2f, deck - 0.3f - down, 1.6f));
        }
    }
}
