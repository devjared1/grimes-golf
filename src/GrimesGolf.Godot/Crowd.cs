using Godot;
using GrimesGolf.Core.Course;

namespace GrimesGolf.Game;

/// <summary>
/// The spectators of one prop (a grandstand, a rope line, a tent) and their sound (docs/regional-scenery-plan.md, 2.3).
/// Seeing them: low-detail figures, all one <see cref="MultiMesh"/>, each in a shirt of its own color, swaying, turning
/// and fidgeting at its own pace in the vertex shader; seated in a grandstand until something brings them to their
/// feet. Hearing them: their murmur, and their reactions, come from where they are (<see cref="AudioStreamPlayer3D"/>),
/// so a crowd behind the green is heard from behind the green. <see cref="Crowds"/> says when to react.
/// </summary>
public partial class Crowd : Node3D
{
    /// <summary>Where one spectator stands (in the prop's own axes, on the floor they stand on), how far they're turned from facing the prop's way, and whether they sit.</summary>
    public readonly record struct Spot(Vector3 At, float Turn, bool Seated);

    private const string ShaderCode = """
        shader_type spatial;
        uniform float stand = 0.0;   // 0: as they are (sitting in the stands); 1: everyone on their feet
        uniform float cheer = 0.0;   // arms up, bouncing
        uniform float clap = 0.0;    // hands together in front
        varying vec3 world_pos;
        varying vec3 tint;
        """ + Scenery.CloudGlsl + """
        vec3 lin(vec3 c) { return c * c * (c * 0.3 + 0.7); }   // near enough sRGB to linear
        void vertex() {
            // COLOR: r which part (0 legs, 1/3 shirt, 2/3 skin, 1 hair or cap); g an arm; b which side (0 left, 1 right).
            // INSTANCE_CUSTOM: rgb the shirt, a this person's own number. UV.x: 1 if they sit; UV.y: 1 on a shin.
            float seed = INSTANCE_CUSTOM.a;
            float ph = seed * 61.7;
            float seated = UV.x;
            // Each gets up at their own moment, and not all of them at all.
            float up = clamp(stand * 1.7 - fract(seed * 7.13) * 0.7, 0.0, 1.0);
            float sit = seated * (1.0 - up);
            float joy = cheer * mix(0.35, 1.0, up);
            vec3 v = VERTEX;
            if (COLOR.r < 0.2) {
                // Sitting, the thighs swing forward level from the hip and the shins hang from the knee.
                vec3 a = v - vec3(0.0, 0.86, 0.0);
                vec3 folded = UV.y > 0.5 ? vec3(a.x, a.y + 0.43, a.z - 0.43) : vec3(a.x, -a.z, a.y);
                v = mix(v, vec3(0.0, 0.86, 0.0) + folded, sit);
            }
            if (COLOR.g > 0.5) {
                float side = COLOR.b * 2.0 - 1.0;
                vec3 sh = vec3(side * 0.25, 1.40, 0.0);
                vec3 a = v - sh;
                // Forward and up about the shoulder (down is 0, ahead a quarter turn, overhead a half).
                float lift = joy * (2.75 + 0.25 * sin(TIME * 8.0 + ph)) + clap * (1.3 + 0.1 * sin(ph)) * (1.0 - joy)
                           + (1.0 - clap) * (1.0 - joy) * 0.12 * sin(TIME * 0.5 + ph * 3.0) * step(0.7, fract(seed * 3.7));
                float c = cos(lift), s = sin(lift);
                a = vec3(a.x, a.y * c - a.z * s, a.y * s + a.z * c);
                // Hands meeting in front and parting, a couple of claps a second.
                float inward = clap * (1.0 - joy) * (0.42 + 0.28 * sin(TIME * 14.0 + ph * 5.0));
                float ci = cos(side * inward), si = sin(side * inward);
                a = vec3(a.x * ci + a.z * si, a.y, -a.x * si + a.z * ci);
                v = sh + a;
            }
            // Weight from foot to foot, the shoulders turning now and then to talk to a neighbor.
            float sway = sin(TIME * (0.5 + seed * 0.6) + ph) * 0.025 * (1.0 - sit * 0.6);
            v.x += sway * v.y;
            float look = sin(TIME * 0.23 + ph * 2.0) * 0.35 * step(0.55, fract(seed * 11.1)) * smoothstep(0.9, 1.3, v.y);
            v = vec3(v.x * cos(look) + v.z * sin(look), v.y, -v.x * sin(look) + v.z * cos(look));
            v.y += joy * up * abs(sin(TIME * 6.0 + ph)) * 0.09;
            // Sitting: down onto the bench behind them.
            v.y -= sit * 0.42;
            v.z += sit * 0.2;
            VERTEX = v;
            world_pos = (MODEL_MATRIX * vec4(v, 1.0)).xyz;

            float h1 = fract(seed * 13.71), h2 = fract(seed * 29.37), h3 = fract(seed * 5.13), h4 = fract(seed * 47.9);
            vec3 skin = lin(mix(vec3(0.95, 0.78, 0.65), vec3(0.38, 0.24, 0.16), h1 * h1));
            vec3 legs = h2 < 0.38 ? vec3(0.66, 0.58, 0.42) : h2 < 0.66 ? vec3(0.06, 0.07, 0.13) : h2 < 0.82 ? vec3(0.78, 0.78, 0.76) : vec3(0.12, 0.12, 0.12);
            vec3 hair = h4 < 0.3 ? vec3(0.03, 0.02, 0.015) : h4 < 0.55 ? vec3(0.12, 0.07, 0.035) : h4 < 0.7 ? vec3(0.45, 0.33, 0.16) : vec3(0.4, 0.4, 0.38);
            vec3 cap = h3 < 0.2 ? vec3(0.85) : h3 < 0.32 ? vec3(0.05, 0.06, 0.15) : h3 < 0.4 ? INSTANCE_CUSTOM.rgb : hair;
            float part = COLOR.r;
            tint = part < 0.2 ? legs : part < 0.5 ? INSTANCE_CUSTOM.rgb : part < 0.8 ? skin : cap;
        }
        void fragment() {
            ALBEDO = tint * cloud_light(world_pos, TIME, PROJECTION_MATRIX);
            ROUGHNESS = 0.9;
            SPECULAR = 0.2;
        }
        """;

    /// <summary>Shirt colors, in proportion to how often they're worn to a golf tournament (whites, navies and pastels).</summary>
    private static readonly Color[] Shirts =
    {
        new(0.95f, 0.95f, 0.93f), new(0.95f, 0.95f, 0.93f), new(0.95f, 0.95f, 0.93f), new(0.10f, 0.14f, 0.32f), new(0.10f, 0.14f, 0.32f),
        new(0.55f, 0.72f, 0.88f), new(0.80f, 0.15f, 0.14f), new(0.95f, 0.66f, 0.74f), new(0.98f, 0.85f, 0.35f), new(0.20f, 0.45f, 0.28f),
        new(0.12f, 0.12f, 0.13f), new(0.55f, 0.56f, 0.58f), new(0.95f, 0.55f, 0.20f), new(0.70f, 0.62f, 0.85f), new(0.30f, 0.60f, 0.62f),
    };

    private static ArrayMesh? _figure, _seatedFigure;
    private static Shader? _shader;

    private readonly PlacedProp _prop;
    private readonly List<Spot> _spots;
    private ShaderMaterial _material = null!;
    private MultiMeshInstance3D? _figures;
    private readonly AudioStreamPlayer3D _murmur = new(), _voice = new();
    private Tween? _moving, _level;
    private float _murmurDb;

    public Crowd(PlacedProp prop, List<Spot> spots)
    {
        _prop = prop;
        _spots = spots;
    }

    // Godot needs a parameterless constructor for scripts it may instantiate itself.
    public Crowd() : this(null!, new List<Spot>()) { }

    /// <summary>Where the crowd is on the course, for who's in earshot of what.</summary>
    public P2 At => PropShapes.CrowdAt(_prop);

    /// <summary>How many there are.</summary>
    public int People => _spots.Count;

    /// <summary>A crowd's loudness by its size: a full big grandstand a few decibels over a medium one, a rope line well under.</summary>
    private float SizeDb => Mathf.Clamp(8 * Mathf.Log(Mathf.Max(People, 1) / 340f) / Mathf.Log(10), -9, 4);

    public override void _Ready()
    {
        if (_prop == null) return;
        _shader ??= new Shader { Code = ShaderCode };
        _material = new ShaderMaterial { Shader = _shader };
        var middle = _spots.Count == 0 ? Vector3.Zero : _spots.Aggregate(Vector3.Zero, (s, p) => s + p.At) / _spots.Count;
        foreach (var player in new[] { _murmur, _voice })
        {
            player.Position = middle + Vector3.Up * 2;
            // Heard a long way off over open ground, fading as a crowd does: half as loud for each doubling past its own size.
            player.UnitSize = 18 + Mathf.Sqrt(People) * 0.8f;
            player.AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance;
            player.MaxDistance = 900;
            player.DopplerTracking = AudioStreamPlayer3D.DopplerTrackingEnum.Disabled;
            AddChild(player);
        }
        _murmurDb = -13 + SizeDb;
    }

    /// <summary>Whether the figures are drawn (the Tournament day setting, and not on the Low preset or the iPad).</summary>
    public void ShowFigures(bool show)
    {
        if (show && _figures == null && _spots.Count > 0) _figures = BuildFigures();
        if (_figures != null) _figures.Visible = show;
    }

    private MultiMeshInstance3D BuildFigures()
    {
        // One crowd is all seated (a grandstand) or all standing (a rope line, a tent); the mesh's UV says which.
        bool seated = _spots[0].Seated;
        var mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseCustomData = true,
            Mesh = seated ? _seatedFigure ??= Figure(seated: true) : _figure ??= Figure(),
            InstanceCount = _spots.Count,
        };
        var rng = new Random(_spots.Count * 7919 + (int)(_prop.At.X * 13));
        var bounds = new Aabb(_spots[0].At, Vector3.Zero);
        for (int i = 0; i < _spots.Count; i++)
        {
            var s = _spots[i];
            float height = 0.92f + rng.NextSingle() * 0.16f, build = 0.9f + rng.NextSingle() * 0.25f;
            var basis = new Basis(Vector3.Up, s.Turn).Scaled(new Vector3(build, height, build));
            mm.SetInstanceTransform(i, new Transform3D(basis, s.At));
            var shirt = Shirts[rng.Next(Shirts.Length)].SrgbToLinear();
            mm.SetInstanceCustomData(i, new Color(shirt.R, shirt.G, shirt.B, rng.NextSingle() * 0.999f));
            bounds = bounds.Merge(new Aabb(s.At - new Vector3(1, 1, 1), new Vector3(2, 3.5f, 2)));
        }
        mm.CustomAabb = bounds;
        var node = new MultiMeshInstance3D
        {
            Multimesh = mm,
            MaterialOverride = _material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On,
            VisibilityRangeEnd = 650,
        };
        AddChild(node);
        return node;
    }

    /// <summary>
    /// A spectator about 1.75 wu tall standing on its origin, facing −Z: legs, a shirt, arms (upper in the shirt,
    /// lower bare), a head and a cap or hair, all boxes. Vertex colors say which part is which (see the shader).
    /// </summary>
    private static ArrayMesh Figure(bool seated = false)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        void Box(Vector3 center, Vector3 size, float part, bool arm = false, float side = 0, bool shin = false)
        {
            var h = size / 2;
            foreach (var (n, u) in new[] { (Vector3.Right, Vector3.Up), (Vector3.Left, Vector3.Up), (Vector3.Up, Vector3.Back), (Vector3.Down, Vector3.Back), (Vector3.Back, Vector3.Right), (Vector3.Forward, Vector3.Right) })
            {
                var v = n.Cross(u);
                Vector3 C(float a, float b) => center + (n + u * a + v * b) * h;
                var quad = new[] { C(-1, -1), C(1, -1), C(1, 1), C(-1, 1) };
                // (Front faces wind clockwise seen from outside: flip if this order doesn't.)
                if ((quad[1] - quad[0]).Cross(quad[3] - quad[0]).Dot(n) > 0) (quad[1], quad[3]) = (quad[3], quad[1]);
                foreach (int k in new[] { 0, 1, 2, 0, 2, 3 })
                {
                    st.SetNormal(n);
                    st.SetColor(new Color(part, arm ? 1 : 0, side > 0 ? 1 : 0));
                    st.SetUV(new Vector2(seated ? 1 : 0, shin ? 1 : 0));
                    st.AddVertex(quad[k]);
                }
            }
        }
        const float Legs = 0.86f;
        foreach (float x in new[] { -0.095f, 0.095f })
        {
            Box(new Vector3(x, Legs * 0.75f, 0), new Vector3(0.15f, Legs / 2, 0.19f), 0);
            Box(new Vector3(x, Legs * 0.25f, 0), new Vector3(0.14f, Legs / 2, 0.17f), 0, shin: true);
        }
        Box(new Vector3(0, Legs + 0.29f, 0), new Vector3(0.40f, 0.58f, 0.24f), 1 / 3f);
        Box(new Vector3(0, 1.47f, 0), new Vector3(0.09f, 0.06f, 0.09f), 2 / 3f);
        Box(new Vector3(0, 1.6f, -0.01f), new Vector3(0.19f, 0.23f, 0.21f), 2 / 3f);
        Box(new Vector3(0, 1.725f, 0), new Vector3(0.21f, 0.06f, 0.23f), 1);
        foreach (float side in new[] { -1f, 1f })
        {
            Box(new Vector3(side * 0.25f, 1.27f, 0), new Vector3(0.1f, 0.28f, 0.12f), 1 / 3f, arm: true, side);
            Box(new Vector3(side * 0.25f, 0.99f, 0), new Vector3(0.08f, 0.3f, 0.09f), 2 / 3f, arm: true, side);
        }
        return st.Commit();
    }

    // ---- sound ---------------------------------------------------------------------------------------------------

    /// <summary>Starts or stops their murmur (when the setting or the sound effects go on or off).</summary>
    public void Murmur(bool on)
    {
        if (!on) { _murmur.Stop(); _voice.Stop(); return; }
        if (_murmur.Playing || CrowdSound.Murmur is not { } loop) return;
        _murmur.Stream = loop;
        _murmur.VolumeDb = _murmurDb;
        // Each crowd from its own place in the loop, so two never talk in step.
        _murmur.Play((float)(new Random(People + (int)_prop.At.Z).NextDouble() * CrowdSound.MurmurSeconds));
    }

    /// <summary>The crowd hushes for the shot.</summary>
    public void Hush()
    {
        if (!_murmur.Playing) return;
        _level?.Kill();
        _level = CreateTween();
        _level.TweenProperty(_murmur, "volume_db", _murmurDb - 16, 1.2f);
    }

    /// <summary>Back to talking among themselves, after <paramref name="after"/> seconds.</summary>
    public void Settle(float after)
    {
        if (!_murmur.Playing) return;
        _level?.Kill();
        _level = CreateTween();
        _level.TweenInterval(after);
        _level.TweenProperty(_murmur, "volume_db", _murmurDb, 3.0f);
    }

    /// <summary>Reacts to a shot: the sound from where they are, and the figures with it. Returns how long it lasts (s).</summary>
    public float React(CrowdCall call, bool sound)
    {
        float lasts = 0;
        if (sound && CrowdSound.For(call) is { } clip)
        {
            _voice.Stream = clip.Stream;
            _voice.VolumeDb = clip.VolumeDb + SizeDb;
            _voice.PitchScale = 1 + (float)(new Random().NextDouble() - 0.5) * 0.05f;
            _voice.Play();
            lasts = (float)clip.Stream.GetLength();
        }
        Move(call);
        return Math.Max(lasts, 2);
    }

    /// <summary>On their feet with their arms up for a roar, clapping for applause; a groan or a boo they sit through.</summary>
    private void Move(CrowdCall call)
    {
        if (_figures == null) return;
        _moving?.Kill();
        _moving = CreateTween();
        float level = (float)call.Level;
        switch (call.Reaction)
        {
            case CrowdReaction.Roar:
                _moving.SetParallel();
                _moving.TweenMethod(Callable.From<float>(v => _material.SetShaderParameter("stand", v)), 0f, 1f, 0.7f);
                _moving.TweenMethod(Callable.From<float>(v => _material.SetShaderParameter("cheer", v)), 0f, 1f, 0.5f);
                _moving.Chain().TweenInterval(3.5f);
                _moving.Chain().TweenMethod(Callable.From<float>(v => { _material.SetShaderParameter("cheer", v); _material.SetShaderParameter("clap", 1 - v); }), 1f, 0f, 1.0f);
                _moving.Chain().TweenInterval(1.5f);
                _moving.Chain().TweenMethod(Callable.From<float>(v => { _material.SetShaderParameter("stand", v); _material.SetShaderParameter("clap", v); }), 1f, 0f, 1.5f);
                break;
            case CrowdReaction.Applause:
                _material.SetShaderParameter("cheer", 0f);
                _moving.TweenMethod(Callable.From<float>(v => _material.SetShaderParameter("clap", v)), 0f, 1f, 0.3f);
                if (level > 0.8f) _moving.Parallel().TweenMethod(Callable.From<float>(v => _material.SetShaderParameter("stand", v)), 0f, 0.6f, 0.8f);
                _moving.TweenInterval(1.5f + 2.5f * level);
                _moving.TweenMethod(Callable.From<float>(v => { _material.SetShaderParameter("clap", v); _material.SetShaderParameter("stand", Mathf.Min(v, 0.6f) * (level > 0.8f ? 1 : 0)); }), 1f, 0f, 1.0f);
                break;
            default:
                _material.SetShaderParameter("clap", 0f);
                _material.SetShaderParameter("cheer", 0f);
                _material.SetShaderParameter("stand", 0f);
                break;
        }
    }
}
