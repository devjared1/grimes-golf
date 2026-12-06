using Godot;
using GrimesGolf.Core.Storage;

namespace GrimesGolf.Game;

/// <summary>
/// The small things that move on a course: leaves that blow off the trees in a gust when the wind is up, and now and
/// then a few birds crossing high over the treetops. Neither is ever near the ball: the leaves are specks, and the
/// birds fly far off and higher than a shot climbs. Not on the Low preset or the iPad.
/// </summary>
public partial class CourseLife : Node3D
{
    private const string BirdShader = """
        shader_type spatial;
        render_mode unshaded, cull_disabled;
        void vertex() {
            // Wings beat about the body (the middle of the mesh), each bird in its own time.
            float beat = sin(TIME * 7.5 + INSTANCE_CUSTOM.x * 6.2832);
            VERTEX.y += abs(VERTEX.x) * (0.25 + 0.75 * beat) * 0.55;
        }
        void fragment() { ALBEDO = vec3(0.045, 0.045, 0.05); }
        """;

    private const float BirdSpeed = 13f, LeafWind = 8f;

    private readonly RandomNumberGenerator _rng = new();
    private CpuParticles3D? _leaves;
    private MultiMeshInstance3D? _flock;
    private Vector3 _flockHeading;
    private double _nextGust = 6, _nextFlock = 12, _flockFor;

    public static bool UsedOn(GraphicsQuality q)
    {
#if GG_IOS
        return false;
#else
        return q != GraphicsQuality.Low;
#endif
    }

    public override void _Ready()
    {
        _rng.Seed = 20;
        _leaves = new CpuParticles3D
        {
            Emitting = false, OneShot = true, Explosiveness = 0.35f, Lifetime = 7, Amount = 26, LocalCoords = false,
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Box, EmissionBoxExtents = new Vector3(38, 5, 38),
            Spread = 25, Gravity = new Vector3(0, -1.1f, 0),
            AngleMin = 0, AngleMax = 360, AngularVelocityMin = -260, AngularVelocityMax = 260,
            ScaleAmountMin = 0.07f, ScaleAmountMax = 0.13f,
            ColorInitialRamp = new Gradient { Colors = [new Color(0.33f, 0.45f, 0.14f), new Color(0.62f, 0.52f, 0.16f), new Color(0.5f, 0.3f, 0.12f)], Offsets = [0, 0.6f, 1] },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Mesh = new QuadMesh
            {
                Size = new Vector2(1, 0.6f),
                Material = new StandardMaterial3D
                {
                    VertexColorUseAsAlbedo = true, BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles, BillboardKeepScale = true,
                    Roughness = 1, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                },
            },
        };
        AddChild(_leaves);

        // A bird: two wings swept back from the body. (Drawn at more than twice life size where they're placed: true
        // to scale, a bird that far off is a speck a screen can't show.)
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        foreach (float side in new[] { -1f, 1f })
        {
            st.AddVertex(new Vector3(0, 0, -0.22f));
            st.AddVertex(new Vector3(side * 0.75f, 0, 0.12f));
            st.AddVertex(new Vector3(0, 0, 0.2f));
        }
        var birds = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true, Mesh = st.Commit() };
        _flock = new MultiMeshInstance3D
        {
            Multimesh = birds, Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new ShaderMaterial { Shader = new Shader { Code = BirdShader } },
            ExtraCullMargin = 4,
        };
        AddChild(_flock);
    }

    public override void _Process(double delta)
    {
        var cam = GetViewport().GetCamera3D();
        if (cam == null || _leaves == null || _flock == null) return;
        bool on = UsedOn(Graphics.Current);
        var (along, mph) = ModelTrees.Wind;
        var wind = new Vector3(along.X, 0, along.Y);

        // Leaves: a gust's worth from the treetops upwind of the camera, more of them the harder it blows.
        _nextGust -= delta;
        if (_nextGust <= 0)
        {
            _nextGust = _rng.RandfRange(7, 20);
            if (on && mph >= LeafWind)
            {
                float speed = mph * 0.45f * 0.5f;   // (a leaf is carried at about half the wind's speed; 1 mph = 0.45 wu/s)
                _leaves.GlobalPosition = cam.GlobalPosition - wind * (speed * 3) + new Vector3(0, 9, 0);
                _leaves.Direction = (wind + Vector3.Down * 0.15f).Normalized();
                _leaves.InitialVelocityMin = speed * 0.7f;
                _leaves.InitialVelocityMax = speed * 1.3f;
                _leaves.Amount = (int)Mathf.Clamp(mph * 2.2f, 16, 60);
                _leaves.Restart();
            }
        }

        // Birds: a small flock on a straight line well off to one side, then nothing for a while.
        if (_flock.Visible)
        {
            _flock.Position += _flockHeading * (float)(BirdSpeed * delta);
            _flockFor -= delta;
            if (_flockFor <= 0 || !on) _flock.Visible = false;
            return;
        }
        _nextFlock -= delta;
        if (_nextFlock > 0 || !on) return;
        _nextFlock = _rng.RandfRange(45, 110);
        _flockFor = 34;
        // Across the view, in front of the camera: starting off to one side, 140 to 260 wu out, 45 to 70 wu up.
        var ahead = -cam.GlobalBasis.Z; ahead.Y = 0;
        if (ahead.LengthSquared() < 1e-4f) return;
        ahead = ahead.Normalized();
        var right = ahead.Cross(Vector3.Up);
        float side = _rng.Randf() < 0.5f ? -1 : 1;
        _flockHeading = (right * -side + ahead * _rng.RandfRange(-0.35f, 0.35f)).Normalized();
        _flock.GlobalPosition = cam.GlobalPosition + ahead * _rng.RandfRange(140, 260) + right * (side * BirdSpeed * (float)_flockFor * 0.5f)
                                + Vector3.Up * _rng.RandfRange(45, 70);
        var birds = _flock.Multimesh;
        birds.InstanceCount = _rng.RandiRange(4, 9);
        var turn = Basis.LookingAt(_flockHeading, Vector3.Up);
        for (int i = 0; i < birds.InstanceCount; i++)
        {
            // A loose skein: each bird back and out from the one ahead, none quite level.
            int row = (i + 1) / 2;
            var offset = new Vector3((i % 2 == 0 ? 1 : -1) * row * _rng.RandfRange(4f, 6f), _rng.RandfRange(-2f, 2f), row * _rng.RandfRange(4.5f, 7f));
            birds.SetInstanceTransform(i, new Transform3D(turn.Scaled(Vector3.One * _rng.RandfRange(2.0f, 2.5f)), turn * offset));
            birds.SetInstanceCustomData(i, new Color(_rng.Randf(), 0, 0, 0));
        }
        _flock.Visible = true;
    }
}
