using Godot;

namespace GrimesGolf.Game;

/// <summary>
/// A flagstick: a thin pole with a flag, standing at its origin. The pole is drawn at its real thickness up close and
/// widened with distance so it never thins to nothing; the flag grows a little with distance so far pins stay
/// readable. <see cref="Pull"/> hides it (pulled for putting).
/// </summary>
public partial class Flagstick : Node3D
{
    private const float PoleRadius = 0.008f;   // ~5/8 in across
    private const float Height = 2.13f;        // 7 ft

    private readonly Color _color;
    private readonly float _scale;

    /// <summary>Grow the flag with distance (off when the caller already sized it for distance, like range targets).</summary>
    public bool GrowFlag { get; init; } = true;
    /// <summary>
    /// The flag's cloth. With a wind set it ripples from the pole out, faster and wider the harder it blows, and in
    /// still air it hangs down the pole. With none set (<c>wind</c> below 0) it's the stiff board it always was.
    /// </summary>
    private const string ClothShader = """
        shader_type spatial;
        render_mode cull_disabled;
        uniform vec3 color : source_color;
        uniform float span = 0.75;
        uniform float wind = -1.0;   // mph
        varying float fold;
        void vertex() {
            fold = 0.0;
            if (wind >= 0.0) {
                float out_ = clamp(VERTEX.x / span + 0.5, 0.0, 1.0);   // 0 at the pole, 1 at the fly end
                float blow = clamp(wind / 16.0, 0.0, 1.0);
                float limp = 1.0 - smoothstep(1.0, 8.0, wind);
                float phase = out_ * 7.0 - TIME * (2.5 + wind * 0.5) + MODEL_MATRIX[3].x + MODEL_MATRIX[3].z;
                fold = cos(phase) * out_ * (0.4 + 0.6 * blow) * (1.0 - limp) + cos(out_ * 9.0) * limp * 0.6;
                VERTEX.z += sin(phase) * out_ * span * (0.035 + 0.075 * blow) * (1.0 - limp * 0.6) + sin(out_ * 9.0) * span * 0.05 * limp * out_;
                VERTEX.y += sin(phase * 0.6 + 1.3) * out_ * span * 0.035 * blow;
                // Limp cloth falls: the fly end comes in to the pole and down.
                VERTEX.y -= out_ * span * 0.85 * limp;
                VERTEX.x -= out_ * span * 0.62 * limp;
            }
        }
        void fragment() {
            // (The folds catch the light and shade one another.)
            ALBEDO = color * (1.0 + fold * 0.3);
            EMISSION = color * 0.3 * (1.0 + fold * 0.3);
        }
        """;

    private ShaderMaterial? _cloth;
    private MeshInstance3D _pole = null!;
    private Node3D _flag = null!;
    private Vector3 _standAt;

    public Flagstick(Color color, float scale = 1)
    {
        _color = color;
        _scale = scale;
    }

    public Flagstick() : this(Colors.Red) { }

    public override void _Ready()
    {
        float h = Height * _scale;
        _pole = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = PoleRadius, BottomRadius = PoleRadius, Height = h, RadialSegments = 8, Rings = 1 },
            Position = new Vector3(0, h / 2, 0),
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.95f, 0.95f, 0.95f) },
        };
        AddChild(_pole);
        // The flag hangs from the top of the pole; its node is scaled with distance around that point.
        _flag = new Node3D { Position = new Vector3(0, h, 0), Rotation = new Vector3(0, _pendingYaw, 0) };
        _cloth = new ShaderMaterial { Shader = new Shader { Code = ClothShader } };
        _cloth.SetShaderParameter("color", _color);
        _cloth.SetShaderParameter("span", 0.75f * _scale);
        _cloth.SetShaderParameter("wind", _pendingMph);
        _flag.AddChild(new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new Vector2(0.75f * _scale, 0.5f * _scale), Orientation = PlaneMesh.OrientationEnum.Z, SubdivideWidth = 12, SubdivideDepth = 5 },
            Position = new Vector3(0.375f * _scale, -0.25f * _scale, 0),
            MaterialOverride = _cloth,
        });
        AddChild(_flag);
        _standAt = Position;
    }

    public override void _Process(double delta)
    {
        var cam = GetViewport().GetCamera3D();
        if (cam == null) return;
        float d = cam.GlobalPosition.DistanceTo(GlobalPosition);
        // Keep the pole ~2-3 px wide however far away it is.
        float widen = Mathf.Max(1f, d * 0.0012f / PoleRadius);
        _pole.Scale = new Vector3(widen, 1, widen);
        if (GrowFlag) _flag.Scale = Vector3.One * Mathf.Max(1f, d / 90f);
    }

    /// <summary>Turns the flag to stream along <paramref name="downwind"/> (a horizontal world direction; null = the way it was built).</summary>
    /// <param name="mph">The wind's speed: the flag ripples with it, and hangs limp when it's calm. Below 0 = stiff, as built.</param>
    public void SetWind(Vector3? downwind, float mph = -1)
    {
#if GG_IOS
        mph = -1;
#endif
        _pendingMph = mph;
        _cloth?.SetShaderParameter("wind", mph);
        // The flag hangs along the pole's local +X; turning it about the pole by θ points it at (cos θ, 0, −sin θ).
        float yaw = downwind is { } d ? Mathf.Atan2(-d.Z, d.X) : 0;
        if (_flag != null) _flag.Rotation = new Vector3(0, yaw, 0);
        else _pendingYaw = yaw;
    }

    private float _pendingYaw, _pendingMph = -1;

    /// <summary>Back in the hole.</summary>
    public void Stand()
    {
        Basis = Basis.Identity;
        Position = _standAt;
        Visible = true;
    }

    /// <summary>Pulled out of the hole and out of sight, pole and flag both (a putt has no flagstick in view).</summary>
    public void Pull() => Visible = false;
}
