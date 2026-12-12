using Godot;
using GrimesGolf.Core.Course;

namespace GrimesGolf.Game;

/// <summary>
/// A course's own scenery (<see cref="CourseLandmarks"/>), modeled in code like <see cref="Props"/>: stone arch
/// bridges where its mapped bridges are marked as such, azaleas, dogwoods and beds of flowers in bloom, native grass,
/// the trees it names (each as its species), and its props (drawn by <see cref="PropLibrary"/>, from <see cref="CourseWorld"/>). Nothing drawn here stops a
/// ball but the named trees, which are in <see cref="Course.Obstacles"/> like the surveyed ones; a ball on a bridge
/// still lies on the path at the level of the ground.
/// </summary>
public static class Landmarks
{
    public static void Add(Node3D parent, Course course, Func<P2, float> groundAt)
    {
        var marks = course.Landmarks;
        if (course.Holes.Count == 0 || (marks.IsEmpty && course.NamedTrees.Count == 0)) return;
        var hole = course.Holes[0];   // a mapped course's holes share their feature lists
        foreach (var bridge in hole.Bridges.OfType<Strip>().Where(marks.IsStoneBridge))
            if (StoneBridge(bridge, hole, groundAt) is { } built) parent.AddChild(built);
        AddAzaleas(parent, course, hole, groundAt);
        AddFlowerAreas(parent, course, hole, groundAt);
        AddNativeGrass(parent, course, hole, groundAt);
        AddNamedTrees(parent, course, groundAt);
    }

    // ---- named trees -----------------------------------------------------------------------------

    /// <summary>
    /// The trees the landmarks name, each as its species from whichever tree pack has it (or the nearest there is),
    /// turned to face its bearing and leaning toward it. Without tree models (Low, the iPad) they're built in code.
    /// </summary>
    private static void AddNamedTrees(Node3D parent, Course course, Func<P2, float> groundAt)
    {
        var named = course.NamedTrees;
        if (named.Count == 0) return;
        var placed = named.Select(t => (Xform: NamedTreeXform(t, groundAt(t.At)), Tree: t)).ToList();
        var rest = ModelTrees.PlantNamed(parent, placed);
        if (rest.Count > 0) TreeFactory.AddMeasured(parent, rest.Select(t => (Scenery.ToGodot(t.At, groundAt(t.At)), t)).ToList(), course.Region, 17);
    }

    /// <summary>A one-unit tree mesh stood in a named tree's place, at its size, facing and leaning as it says.</summary>
    internal static Transform3D NamedTreeXform(CourseTree t, float ground)
    {
        // (A named tree is the form of its species, whatever the region: see TreeShape.FormOf.)
        var form = TreeShape.FormOf(t, default);
        float width = (float)TreeShape.Width(t, form), height = (float)t.Height;
        float bearing = Mathf.DegToRad((float)t.Facing);
        // (A compass bearing in Godot's frame: north is -Z, east +X.)
        var toward = new Vector3(Mathf.Sin(bearing), 0, -Mathf.Cos(bearing));
        var basis = new Basis(Vector3.Up, -bearing) * Basis.FromScale(new Vector3(width, height, width));
        if (t.Lean > 0) basis = new Basis(Vector3.Up.Cross(toward).Normalized(), Mathf.DegToRad((float)t.Lean)) * basis;
        return new Transform3D(basis, Scenery.ToGodot(t.At, ground) - new Vector3(0, (float)TreeShape.Sunk, 0));
    }

    // ---- stone arch bridges ----------------------------------------------------------------------

    /// <summary>The low wall along each side of the deck (wu).</summary>
    private const float Curb = 0.32f, CurbHeight = 0.34f;

    private const string StoneShader = """
        shader_type spatial;
        varying vec3 world_pos;
        """ + Scenery.CloudGlsl + """
        float hash1(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
        vec2 hash2(vec2 p) { return fract(sin(vec2(dot(p, vec2(127.1, 311.7)), dot(p, vec2(269.5, 183.3)))) * 43758.5453); }
        float vnoise(vec2 p) {
            vec2 i = floor(p); vec2 f = fract(p); f = f * f * (3.0 - 2.0 * f);
            return mix(mix(hash1(i), hash1(i + vec2(1, 0)), f.x), mix(hash1(i + vec2(0, 1)), hash1(i + vec2(1, 1)), f.x), f.y);
        }
        void vertex() {
            world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
        }
        void fragment() {
            // (UV is in world units along and up, or across, each face; COLOR.r marks the turf laid on the deck.)
            vec3 c;
            if (COLOR.r > 0.5) {
                float n = vnoise(UV * 9.0) * 0.5 + vnoise(UV * 40.0) * 0.5;
                c = mix(vec3(0.05, 0.17, 0.04), vec3(0.08, 0.24, 0.055), n);
            } else {
                // Fieldstone: uneven stones a hand or two across, each its own grey or tan, set in dark joints.
                vec2 p = UV * vec2(2.5, 3.3) + vec2(vnoise(UV * 1.7), vnoise(UV * 1.7 + 9.0)) * 0.7;
                vec2 cell = floor(p); vec2 f = fract(p);
                float d1 = 8.0; float d2 = 8.0; vec2 id = vec2(0.0);
                for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++) {
                    vec2 g = vec2(float(i), float(j));
                    float d = length(g + hash2(cell + g) * 0.8 + 0.1 - f);
                    if (d < d1) { d2 = d1; d1 = d; id = cell + g; } else if (d < d2) { d2 = d; }
                }
                float joint = smoothstep(0.03, 0.15, d2 - d1);
                vec3 stone = mix(vec3(0.21, 0.195, 0.175), vec3(0.42, 0.39, 0.345), hash1(id + 3.7));
                stone = mix(stone, vec3(0.30, 0.23, 0.15), step(0.8, hash1(id + 11.3)) * 0.6);
                stone *= 0.86 + 0.28 * vnoise(UV * 23.0);
                // Each stone's face stands a little proud of its joints.
                c = mix(vec3(0.085, 0.08, 0.072), stone * (0.8 + 0.2 * smoothstep(0.03, 0.4, d2 - d1)), joint);
                // Too far off to tell one stone from the next, the wall is their one grey.
                c = mix(c, vec3(0.27, 0.25, 0.225), smoothstep(0.35, 1.2, length(fwidth(p))));
            }
            ALBEDO = c * cloud_light(world_pos, TIME, PROJECTION_MATRIX);
            ROUGHNESS = 0.95;
            SPECULAR = 0.2;
        }
        """;

    private static ShaderMaterial? _stone;
    private static ShaderMaterial Stone => _stone ??= new ShaderMaterial { Shader = new Shader { Code = StoneShader } };

    /// <summary>One arch under a bridge: from <c>From</c> to <c>To</c> along it, springing at <c>Spring</c> and <c>Crown</c> high in the middle.</summary>
    private sealed record Opening(double From, double To, float Spring, float Crown)
    {
        public bool Holds(double s) => s > From && s < To;
        public float Top(double s)
        {
            double u = (s - (From + To) / 2) / ((To - From) / 2);
            return Spring + (Crown - Spring) * (float)Math.Sqrt(Math.Max(0, 1 - u * u));
        }
    }

    /// <summary>
    /// A stone footbridge on a mapped bridge's line: fieldstone walls with an arch (or a few) over the water, a deck
    /// that humps up over them from the ground at each end, turf on the deck and a low stone curb along each side.
    /// Null for a bridge too short to make one of.
    /// </summary>
    public static MeshInstance3D? StoneBridge(Strip line, Hole hole, Func<P2, float> groundAt)
    {
        P2 a = line.Points[0], b = line.Points[^1];
        double length = a.DistanceTo(b);
        if (length < 4) return null;
        P2 along = (b - a) * (1 / length), across = new(-along.Z, along.X);
        float half = (float)Math.Max(line.Width, 3.0) / 2 + Curb;
        float groundA = groundAt(a), groundB = groundAt(b);
        float rise = (float)Math.Clamp(length * 0.06, 0.9, 1.7);

        P2 At(double s, double o) => a + along * s + across * o;
        Vector3 P(double s, double o, float y) => Scenery.ToGodot(At(s, o), y);
        float Deck(double s)
        {
            double t = Math.Clamp(s / length, 0, 1);
            return Mathf.Lerp(groundA, groundB, (float)t) + rise * (float)Math.Pow(Math.Sin(Math.PI * t), 1.3) + 0.06f;
        }
        // The lowest ground under the bridge's width (the water, over the creek): the walls go down past it.
        float Under(double s) => Math.Min(groundAt(At(s, 0)), Math.Min(groundAt(At(s, -half)), groundAt(At(s, half))));

        // The water it crosses, along its line (the middle of it, if the map has none under it).
        double wet0 = double.NaN, wet1 = double.NaN;
        for (double s = 0; s <= length; s += 0.25)
        {
            if (!hole.Water.Any(w => w.Contains(At(s, 0)))) continue;
            if (double.IsNaN(wet0)) wet0 = s;
            wet1 = s;
        }
        if (double.IsNaN(wet0)) { wet0 = length * 0.3; wet1 = length * 0.7; }
        wet0 = Math.Max(wet0 - 0.4, 1.0);
        wet1 = Math.Min(wet1 + 0.4, length - 1.0);

        // Arches about 5 wu wide across the water, with a pier between each two.
        const double pier = 0.8;
        var openings = new List<Opening>();
        if (wet1 - wet0 >= 2)
        {
            int count = Math.Clamp((int)Math.Round((wet1 - wet0) / 5.5), 1, 5);
            double wide = (wet1 - wet0 - (count - 1) * pier) / count;
            for (int i = 0; i < count; i++)
            {
                double from = wet0 + i * (wide + pier), to = from + wide;
                float spring = float.MaxValue;
                for (int k = 0; k <= 8; k++) spring = Math.Min(spring, Under(from + wide * k / 8));
                float crown = Deck((from + to) / 2) - 0.42f;
                if (crown - spring >= 0.4f) openings.Add(new Opening(from, to, spring, crown));
            }
        }

        // Where the bridge is cut across: evenly along it, and closely round each arch (closest where it's steepest).
        var cuts = new List<double>();
        int even = (int)Math.Ceiling(length / 0.4);
        for (int i = 0; i <= even; i++)
        {
            double s = length * i / even;
            if (!openings.Any(o => o.Holds(s))) cuts.Add(s);
        }
        foreach (var o in openings)
            for (int k = 0; k <= 24; k++) cuts.Add(o.From + (o.To - o.From) * (1 - Math.Cos(Math.PI * k / 24)) / 2);
        cuts.Sort();

        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        var stone = new Color(0, 0, 0);
        var turf = new Color(1, 0, 0);
        // A four-cornered face seen from the side `toward` points to. (Godot draws the side a triangle winds clockwise
        // from, which is the side its cross product points away from.)
        void Face(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 toward, Vector2 u0, Vector2 u1, Vector2 u2, Vector2 u3, Color color)
        {
            var n = (p1 - p0).Cross(p3 - p0);
            if (n.LengthSquared() < 1e-10f) n = (p2 - p1).Cross(p3 - p1);
            if (n.LengthSquared() < 1e-10f) return;
            n = n.Normalized();
            if (n.Dot(toward) > 0) { (p1, p3) = (p3, p1); (u1, u3) = (u3, u1); n = -n; }
            foreach (var (v, uv) in new[] { (p0, u0), (p1, u1), (p2, u2), (p0, u0), (p2, u2), (p3, u3) })
            {
                st.SetNormal(-n);
                st.SetColor(color);
                st.SetUV(uv);
                st.AddVertex(v);
            }
        }
        Vector2 Uv(double u, double v) => new((float)u, (float)v);
        var sideways = Scenery.ToGodot(across);
        var forward = Scenery.ToGodot(along);

        for (int i = 0; i + 1 < cuts.Count; i++)
        {
            double s0 = cuts[i], s1 = cuts[i + 1];
            if (s1 - s0 < 1e-5) continue;
            var arch = openings.FirstOrDefault(o => o.Holds((s0 + s1) / 2));
            float low0 = arch?.Top(s0) ?? Under(s0) - 0.8f, low1 = arch?.Top(s1) ?? Under(s1) - 0.8f;
            float deck0 = Deck(s0), deck1 = Deck(s1), top0 = deck0 + CurbHeight, top1 = deck1 + CurbHeight;
            foreach (float side in new[] { -1f, 1f })
            {
                float outer = side * half, inner = side * (half - Curb);
                // The wall, the top of its curb, and the curb's face on the deck.
                Face(P(s0, outer, low0), P(s1, outer, low1), P(s1, outer, top1), P(s0, outer, top0), sideways * side,
                     Uv(s0, low0), Uv(s1, low1), Uv(s1, top1), Uv(s0, top0), stone);
                Face(P(s0, outer, top0), P(s1, outer, top1), P(s1, inner, top1), P(s0, inner, top0), Vector3.Up,
                     Uv(s0, 20), Uv(s1, 20), Uv(s1, 20 + Curb), Uv(s0, 20 + Curb), stone);
                Face(P(s0, inner, deck0), P(s1, inner, deck1), P(s1, inner, top1), P(s0, inner, top0), sideways * -side,
                     Uv(s0, 40 + deck0), Uv(s1, 40 + deck1), Uv(s1, 40 + top1), Uv(s0, 40 + top0), stone);
            }
            float walk = half - Curb;
            Face(P(s0, -walk, deck0), P(s1, -walk, deck1), P(s1, walk, deck1), P(s0, walk, deck0), Vector3.Up,
                 Uv(s0, -walk), Uv(s1, -walk), Uv(s1, walk), Uv(s0, walk), turf);
            if (arch != null)
            {
                // The underside of the arch, seen from inside it.
                var into = P((arch.From + arch.To) / 2, 0, arch.Spring) - P((s0 + s1) / 2, 0, (low0 + low1) / 2);
                Face(P(s0, -half, low0), P(s1, -half, low1), P(s1, half, low1), P(s0, half, low0), into,
                     Uv(60 + s0 * 1.3, -half), Uv(60 + s1 * 1.3, -half), Uv(60 + s1 * 1.3, half), Uv(60 + s0 * 1.3, half), stone);
            }
        }
        // The curbs' ends.
        foreach (var (s, toward) in new[] { (0.0, -forward), (length, forward) })
            foreach (float side in new[] { -1f, 1f })
            {
                float outer = side * half, inner = side * (half - Curb), deck = Deck(s) - 0.5f, top = Deck(s) + CurbHeight;
                Face(P(s, outer, deck), P(s, inner, deck), P(s, inner, top), P(s, outer, top), toward,
                     Uv(80 + outer, deck), Uv(80 + inner, deck), Uv(80 + inner, top), Uv(80 + outer, top), stone);
            }

        return new MeshInstance3D { Mesh = st.Commit(), MaterialOverride = Stone, CastShadow = GeometryInstance3D.ShadowCastingSetting.On };
    }

    // ---- azaleas ---------------------------------------------------------------------------------

    private const string AzaleaShader = """
        shader_type spatial;
        render_mode cull_disabled;
        varying vec3 world_pos;
        // own: this point of the bush, in world units from its foot (and from its own corner of the pattern).
        // bloom: the color of its flowers.
        varying vec3 own;
        varying vec4 bloom;
        """ + Scenery.CloudGlsl + """
        float hash3(vec3 p) { return fract(sin(dot(p, vec3(127.1, 311.7, 74.7))) * 43758.5453); }
        float vnoise3(vec3 p) {
            vec3 i = floor(p); vec3 f = fract(p); f = f * f * (3.0 - 2.0 * f);
            return mix(mix(mix(hash3(i), hash3(i + vec3(1, 0, 0)), f.x), mix(hash3(i + vec3(0, 1, 0)), hash3(i + vec3(1, 1, 0)), f.x), f.y),
                       mix(mix(hash3(i + vec3(0, 0, 1)), hash3(i + vec3(1, 0, 1)), f.x), mix(hash3(i + vec3(0, 1, 1)), hash3(i + vec3(1, 1, 1)), f.x), f.y), f.z);
        }
        // Blossoms scattered through the bush: x how much of one is here (1 at its middle), y which one.
        vec2 blossoms(vec3 p) {
            vec3 cell = floor(p);
            vec3 at = vec3(hash3(cell + 1.3), hash3(cell + 2.7), hash3(cell + 4.1)) * 0.2 + 0.4;
            float d = length(fract(p) - at);
            float size = 0.42 + 0.14 * hash3(cell + 6.1);
            return vec2(step(hash3(cell), 0.95) * (1.0 - smoothstep(size - 0.1, size, d)), hash3(cell + 8.3));
        }
        void vertex() {
            vec3 off = mat3(MODEL_MATRIX) * VERTEX;
            float seed = INSTANCE_CUSTOM.a * 53.0;
            // A ragged outline: sprays of twigs standing out of the mound here and there.
            VERTEX += NORMAL * (vnoise3(off * 2.6 + seed) - 0.45) * 0.14;
            own = off + seed;
            bloom = INSTANCE_CUSTOM;
            world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
        }
        void fragment() {
            vec3 p = own / 0.075;   // a blossom every three inches or so
            // (Pushed about, so they never fall into rows.)
            p += (vec3(vnoise3(own * 2.3), vnoise3(own * 2.3 + 17.0), vnoise3(own * 2.3 + 41.0)) - 0.5) * 3.0;
            vec2 one = blossoms(p), two = blossoms(p * 1.17 + 31.7);
            float flower = max(one.x, two.x);
            float which = one.x >= two.x ? one.y : two.y;
            // Further off than a blossom can be told from the next, the bush is their color and the leaves', mixed.
            float fine = length(fwidth(p));
            flower = mix(flower, 0.8, smoothstep(0.5, 1.4, fine));
            which = mix(which, 0.5, smoothstep(0.5, 1.4, fine));
            vec3 leaf = vec3(0.055, 0.15, 0.04) * (0.7 + 0.6 * vnoise3(own * 9.0));
            vec3 petal = bloom.rgb * (0.74 + 0.36 * which);
            // Between the blossoms in the light are more of them in the shade, and only here and there a leaf.
            vec3 between = mix(leaf, petal * 0.42, 0.6);
            vec3 c = mix(between, petal, flower) * COLOR.r * cloud_light(world_pos, TIME, PROJECTION_MATRIX);
            ALBEDO = c;
            // Petals let the light through: a bank of them glows even in the shade of the pines.
            BACKLIGHT = c * 0.5;
            EMISSION = petal * flower * COLOR.r * 0.1;
            ROUGHNESS = 0.85;
            SPECULAR = 0.1;
        }
        """;

    /// <summary>The colors azaleas flower in, the pinks more than the rest.</summary>
    private static readonly Color[] Blooms =
    {
        new(0.93f, 0.24f, 0.58f), new(0.96f, 0.58f, 0.74f), new(0.98f, 0.82f, 0.88f), new(0.86f, 0.15f, 0.52f),
        new(0.90f, 0.28f, 0.34f), new(0.66f, 0.30f, 0.74f), new(0.78f, 0.12f, 0.50f),
    };

    private static ShaderMaterial? _azalea;
    private static Mesh[]? _bushes;

    /// <summary>
    /// A mound of leaves one unit wide and one tall, standing on its origin: one big ball of them with smaller ones
    /// crowding round it. Darker low down and inside (vertex color), where less light gets in.
    /// </summary>
    private static ArrayMesh Bush(int seed)
    {
        var rng = new Random(seed);
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        const int around = 8, rings = 4;
        int first = 0;
        var heart = new Vector3(0, 0.3f, 0);
        void Ball(Vector3 center, float radius)
        {
            for (int i = 0; i <= rings; i++)
                for (int j = 0; j <= around; j++)
                {
                    float polar = Mathf.Pi * i / rings, turn = Mathf.Tau * j / around;
                    var outward = new Vector3(Mathf.Sin(polar) * Mathf.Cos(turn), Mathf.Cos(polar), Mathf.Sin(polar) * Mathf.Sin(turn));
                    var v = center + outward * radius * new Vector3(1, 0.9f, 1);
                    // The whole mound shades as one mass, each ball only a swelling on it.
                    st.SetNormal((outward * 0.55f + (v - heart).Normalized() * 0.45f).Normalized());
                    st.SetColor(new Color(Mathf.Clamp(0.6f + 0.45f * v.Y + 0.2f * (new Vector2(v.X, v.Z).Length() - 0.25f), 0.55f, 1f), 0, 0));
                    st.AddVertex(v);
                }
            for (int i = 0; i < rings; i++)
                for (int j = 0; j < around; j++)
                {
                    int p = first + i * (around + 1) + j, q = p + around + 1;
                    st.AddIndex(p); st.AddIndex(p + 1); st.AddIndex(q);
                    st.AddIndex(p + 1); st.AddIndex(q + 1); st.AddIndex(q);
                }
            first += (rings + 1) * (around + 1);
        }
        Ball(new Vector3(0, 0.66f, 0), 0.34f);
        const int round = 6;
        for (int i = 0; i < round; i++)
        {
            float radius = 0.2f + 0.07f * rng.NextSingle();
            float turn = Mathf.Tau * (i + 0.6f * rng.NextSingle()) / round, out_ = 0.49f - radius;
            Ball(new Vector3(Mathf.Cos(turn) * out_, radius * (0.75f + 0.7f * rng.NextSingle()), Mathf.Sin(turn) * out_), radius);
        }
        return st.Commit();
    }

    /// <summary>A smooth 0 to 1 value over the ground, for drifts of one color among the bushes.</summary>
    private static double Drift(P2 p, double scale)
    {
        static double Hash(int x, int z) { unchecked { uint h = (uint)(x * 374761393 + z * 668265263); h = (h ^ (h >> 13)) * 1274126177; return ((h ^ (h >> 16)) & 0xFFFFFF) / (double)0xFFFFFF; } }
        double x = p.X / scale, z = p.Z / scale;
        int xi = (int)Math.Floor(x), zi = (int)Math.Floor(z);
        double fx = x - xi, fz = z - zi;
        fx = fx * fx * (3 - 2 * fx); fz = fz * fz * (3 - 2 * fz);
        double top = Hash(xi, zi) + (Hash(xi + 1, zi) - Hash(xi, zi)) * fx, bottom = Hash(xi, zi + 1) + (Hash(xi + 1, zi + 1) - Hash(xi, zi + 1)) * fx;
        return top + (bottom - top) * fz;
    }

    /// <summary>
    /// Azaleas in full bloom, shoulder to shoulder over the rough inside each bed: bushes of three shapes, each its
    /// own size and one color of flower, in drifts of a color as they're planted. They stand clear of tree trunks,
    /// and those along a bed's edge are lower.
    /// </summary>
    private static void AddAzaleas(Node3D parent, Course course, Hole hole, Func<P2, float> groundAt)
    {
        if (course.Landmarks.AzaleaBeds.Count == 0) return;
        var rng = new Random(12);
        var bushes = new List<(Transform3D Xform, Color Custom)>();
        foreach (var bed in course.Landmarks.AzaleaBeds) PlantBed(bushes, null, course, hole, groundAt, bed, Azalea, rng, null);
        ShowBushes(parent, bushes, null);
    }

    /// <summary>
    /// How a bed is planted: a bush about every <c>Step</c> wu, <c>Width</c> to <c>Width + WidthJitter</c> across and as
    /// tall by the same rule, its foot <c>Lift</c> above the ground (a dogwood's crown stands on a trunk), flowering in
    /// <c>Blooms</c>. <c>AnyGround</c>: on any unmown ground (the first azalea beds keep to the rough).
    /// </summary>
    private sealed record Planting(double Step, float Width, float WidthJitter, float Height, float HeightJitter, float Lift, Color[] Blooms, bool AnyGround);

    private static readonly Planting Azalea = new(1.7, 2.0f, 1.2f, 1.7f, 1.2f, -0.12f, Blooms, false);

    /// <summary>Dogwoods in flower: small trees, a white (now and then pink) crown on a short trunk.</summary>
    private static readonly Planting Dogwood = new(6.5, 4.2f, 1.6f, 2.8f, 1.0f, 1.6f,
        [new(0.97f, 0.96f, 0.92f), new(0.98f, 0.97f, 0.95f), new(0.95f, 0.93f, 0.86f), new(0.96f, 0.84f, 0.88f), new(0.93f, 0.66f, 0.76f)], true);

    /// <summary>A garden bed: low mounds of flowers, of one color if the area gives one.</summary>
    private static Planting Bed(string? color)
    {
        Color[] blooms = [new(0.86f, 0.10f, 0.12f), new(0.97f, 0.80f, 0.16f), new(0.97f, 0.96f, 0.93f), new(0.55f, 0.28f, 0.75f), new(0.98f, 0.52f, 0.12f)];
        if (color != null && Color.FromString(color, new Color(-1, -1, -1)) is var c && c.R >= 0)
            blooms = [c, c.Lightened(0.25f), c.Darkened(0.15f), c.Lightened(0.1f)];
        return new Planting(0.9, 0.9f, 0.5f, 0.45f, 0.25f, -0.05f, blooms, true);
    }

    /// <summary>Ground nothing is planted on: anything mown, sanded, wet or paved.</summary>
    private static bool Unplantable(Lie lie) => lie is Lie.Tee or Lie.Fairway or Lie.Fringe or Lie.Green or Lie.Bunker or Lie.Water or Lie.CartPath;

    /// <summary>
    /// Bushes shoulder to shoulder through a bed, each its own size and one color of flower, in drifts of a color as
    /// they're planted; clear of tree trunks, and lower along the bed's edge. <paramref name="count"/>: about that many.
    /// </summary>
    private static void PlantBed(List<(Transform3D Xform, Color Custom)> bushes, List<Transform3D>? trunksOut, Course course, Hole hole,
        Func<P2, float> groundAt, Polygon bed, Planting how, Random rng, int? count)
    {
        var box = bed.Box;
        double step = count is > 0 and var n ? Math.Max(0.4, Math.Sqrt(bed.Area / n)) : how.Step;
        int left = count ?? int.MaxValue;
        var trunks = (course.StandingTrees ?? course.NamedTrees).Where(t => box.Expand(2).Contains(t.At)).Select(t => t.At).ToList();
        for (double x = box.Min.X; x <= box.Max.X; x += step)
            for (double z = box.Min.Z; z <= box.Max.Z; z += step)
            {
                var p = new P2(x + (rng.NextDouble() - 0.5) * step * 0.9, z + (rng.NextDouble() - 0.5) * step * 0.9);
                float width = how.Width + how.WidthJitter * rng.NextSingle(), height = how.Height + how.HeightJitter * rng.NextSingle(), yaw = rng.NextSingle() * Mathf.Tau;
                double pick = rng.NextDouble(), other = rng.NextDouble();
                if (left <= 0) return;
                var lie = hole.LieAt(p);
                if (!bed.Contains(p) || (how.AnyGround ? Unplantable(lie) : lie != Lie.Rough) || trunks.Any(t => t.DistanceTo(p) < 0.7 + Math.Max(0, how.Lift))) continue;
                if (-bed.DistanceTo(p) < 1.6 && how.Lift < 0.5) { height *= 0.72f; width *= 0.85f; }
                // Mostly the color of the drift it's in, now and then another.
                double drift = Math.Clamp((Drift(p, 7.5) - 0.5) * 1.6 + 0.5, 0, 0.999);
                var color = how.Blooms[(int)((pick < 0.15 ? other : drift) * how.Blooms.Length)].SrgbToLinear();
                var basis = new Basis(Vector3.Up, yaw).Scaled(new Vector3(width, height, width));
                bushes.Add((new Transform3D(basis, Scenery.ToGodot(p, groundAt(p) + how.Lift)), new Color(color.R, color.G, color.B, rng.NextSingle())));
                if (how.Lift > 0.5 && trunksOut != null)
                    trunksOut.Add(new Transform3D(Basis.FromScale(new Vector3(0.22f, how.Lift + height * 0.45f, 0.22f)), Scenery.ToGodot(p, groundAt(p) - 0.1f)));
                left--;
            }
    }

    /// <summary>The landmarks' flower areas: azaleas, dogwoods and garden beds, each area planted on its own.</summary>
    private static void AddFlowerAreas(Node3D parent, Course course, Hole hole, Func<P2, float> groundAt)
    {
        var areas = course.Landmarks.Areas.Where(a => a.Kind == LandmarkAreaKind.Flowers).ToList();
        if (areas.Count == 0) return;
        var bushes = new List<(Transform3D Xform, Color Custom)>();
        var trunks = new List<Transform3D>();
        foreach (var area in areas)
        {
            var how = area.Flower switch
            {
                "azalea" or "azaleas" => Azalea with { AnyGround = true },
                "dogwood" or "dogwoods" => Dogwood,
                _ => Bed(area.Color),
            };
            var c = area.Ring.Centroid;
            PlantBed(bushes, trunks, course, hole, groundAt, area.Ring, how, new Random((int)Math.Round(c.X * 7 + c.Z * 13)), area.Count);
        }
        ShowBushes(parent, bushes, trunks);
    }

    // ---- native grass ----------------------------------------------------------------------------

    /// <summary>Tall unmown grass through each native-grass area: tufts of straw and faded green, swaying.</summary>
    private static void AddNativeGrass(Node3D parent, Course course, Hole hole, Func<P2, float> groundAt)
    {
        var areas = course.Landmarks.Areas.Where(a => a.Kind == LandmarkAreaKind.NativeGrass).ToList();
        if (areas.Count == 0) return;
        Color[] straw = [new(0.62f, 0.55f, 0.32f), new(0.52f, 0.50f, 0.28f), new(0.42f, 0.45f, 0.22f), new(0.70f, 0.62f, 0.40f)];
        var tufts = new List<(Transform3D Xform, Color Tint)>();
        foreach (var area in areas)
        {
            var box = area.Ring.Box;
            var c = area.Ring.Centroid;
            var rng = new Random((int)Math.Round(c.X * 5 + c.Z * 11));
            double step = area.Count is > 0 and var n ? Math.Max(0.25, Math.Sqrt(area.Ring.Area / n)) : 0.55;
            float tall = (float)(area.Height ?? 0.9);
            for (double x = box.Min.X; x <= box.Max.X && tufts.Count < 60000; x += step)
                for (double z = box.Min.Z; z <= box.Max.Z; z += step)
                {
                    var p = new P2(x + (rng.NextDouble() - 0.5) * step, z + (rng.NextDouble() - 0.5) * step);
                    float h = tall * (0.7f + 0.5f * rng.NextSingle()), w = h * (0.6f + 0.3f * rng.NextSingle()), yaw = rng.NextSingle() * Mathf.Tau;
                    var tint = straw[rng.Next(straw.Length)].SrgbToLinear();
                    if (!area.Ring.Contains(p) || Unplantable(hole.LieAt(p))) continue;
                    if (-area.Ring.DistanceTo(p) < 1) h *= 0.7f;
                    tufts.Add((new Transform3D(new Basis(Vector3.Up, yaw).Scaled(new Vector3(w, h, w)), Scenery.ToGodot(p, groundAt(p) - 0.02f)), tint));
                }
        }
        if (tufts.Count == 0) return;
        _tuft ??= GrassPatch.BuildTuft(blades: 14, segments: 3);
        _grass ??= NativeScatter.Material(plant: true);
        foreach (var chunk in tufts.GroupBy(t => ((int)Mathf.Floor(t.Xform.Origin.X / 60), (int)Mathf.Floor(t.Xform.Origin.Z / 60))))
        {
            var list = chunk.ToList();
            var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = _tuft, InstanceCount = list.Count };
            for (int i = 0; i < list.Count; i++)
            {
                mm.SetInstanceTransform(i, list[i].Xform);
                mm.SetInstanceColor(i, list[i].Tint);
            }
            parent.AddChild(new MultiMeshInstance3D
            {
                Multimesh = mm, MaterialOverride = _grass,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                VisibilityRangeEnd = 260,
            });
        }
    }

    private static Mesh? _tuft, _trunk;
    private static ShaderMaterial? _grass;
    private static Material? _bark;

    private static void ShowBushes(Node3D parent, List<(Transform3D Xform, Color Custom)> bushes, List<Transform3D>? trunks)
    {
        if (trunks is { Count: > 0 })
        {
            _trunk ??= new CylinderMesh { TopRadius = 0.35f, BottomRadius = 0.5f, Height = 1, RadialSegments = 6, Rings = 1 };
            _bark ??= new StandardMaterial3D { AlbedoColor = new Color(0.16f, 0.12f, 0.09f), Roughness = 0.95f };
            var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = _trunk, InstanceCount = trunks.Count };
            for (int i = 0; i < trunks.Count; i++)
                mm.SetInstanceTransform(i, trunks[i].Translated(new Vector3(0, trunks[i].Basis.Scale.Y / 2, 0)));
            parent.AddChild(new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = _bark, VisibilityRangeEnd = 900 });
        }
        if (bushes.Count == 0) return;

        _bushes ??= new Mesh[] { Bush(1), Bush(2), Bush(3) };
        _azalea ??= new ShaderMaterial { Shader = new Shader { Code = AzaleaShader } };
        for (int kind = 0; kind < _bushes.Length; kind++)
        {
            var mine = bushes.Where((_, i) => i % _bushes.Length == kind).ToList();
            if (mine.Count == 0) continue;
            var mm = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseCustomData = true,
                Mesh = _bushes[kind],
                InstanceCount = mine.Count,
            };
            var bounds = new Aabb(mine[0].Xform.Origin, Vector3.Zero);
            for (int i = 0; i < mine.Count; i++)
            {
                mm.SetInstanceTransform(i, mine[i].Xform);
                mm.SetInstanceCustomData(i, mine[i].Custom);
                bounds = bounds.Merge(new Aabb(mine[i].Xform.Origin - new Vector3(2, 0.5f, 2), new Vector3(4, 4, 4)));
            }
            mm.CustomAabb = bounds;
            parent.AddChild(new MultiMeshInstance3D
            {
                Multimesh = mm, MaterialOverride = _azalea,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.On,
                VisibilityRangeEnd = 900,
            });
        }
    }
}
