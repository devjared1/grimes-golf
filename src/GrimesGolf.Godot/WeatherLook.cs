using Godot;
using GrimesGolf.Core.Course;

namespace GrimesGolf.Game;

/// <summary>
/// How a round's weather looks (the physics side is <see cref="GameSetup.ApplyTo"/>), in the sky as well as the light:
/// mild is fair-weather cumulus; hot has fewer, higher clouds, warmer light and a hazier horizon; cold has more cloud,
/// flatter and grayer, in cooler light; wet is overcast (a low dark ceiling, soft light, mist in the distance, the
/// clouds' shadows merged into an even dimness) with rain falling around the camera.
/// <para>
/// It also moves the clouds: they drift with the hole's wind (slowly in calm air), and with them their shadows on the
/// ground (see <see cref="SkyDome"/>). A change of weather or wind comes on over a few seconds.
/// </para>
/// </summary>
public partial class WeatherLook : Node3D
{
    /// <summary>The rain's render layer: the main view's only (the overview map doesn't show it).</summary>
    private const uint RainLayer = ShotPlayer.TrailLayer;

    private const float DrawnSkyAmbient = 1.0f;

    /// <summary>A change of weather takes this long (seconds).</summary>
    private const float BlendSeconds = 4;

    /// <summary>
    /// Everything a kind of weather sets. Colors are linear. <c>Cover</c> is the level of the cloud noise where cloud
    /// begins (lower = more cloud; the noise runs about 0.2 to 0.8), <c>ShadowDark</c> how much darker the ground is
    /// under one, <c>CloudBase</c> and <c>CloudThick</c> the layer's height and depth (wu).
    /// </summary>
    private readonly record struct Look(
        Color SunColor, float SunEnergy, float ShadowOpacity, float PhotoSky, float Ambient, float Saturation,
        Color Fog, float FogDensity, float FogSky,
        float Cover, float ShadowDark, float CloudBase, float CloudThick, float CloudRise, float Overcast,
        Color Zenith, Color Horizon, Color CloudLit, Color CloudDark, float HazeReach, float SkyEnergy)
    {
        public static Look Blend(Look a, Look b, float t) => new(
            a.SunColor.Lerp(b.SunColor, t), Mathf.Lerp(a.SunEnergy, b.SunEnergy, t), Mathf.Lerp(a.ShadowOpacity, b.ShadowOpacity, t),
            Mathf.Lerp(a.PhotoSky, b.PhotoSky, t), Mathf.Lerp(a.Ambient, b.Ambient, t), Mathf.Lerp(a.Saturation, b.Saturation, t),
            a.Fog.Lerp(b.Fog, t), Mathf.Lerp(a.FogDensity, b.FogDensity, t), Mathf.Lerp(a.FogSky, b.FogSky, t),
            Mathf.Lerp(a.Cover, b.Cover, t), Mathf.Lerp(a.ShadowDark, b.ShadowDark, t), Mathf.Lerp(a.CloudBase, b.CloudBase, t),
            Mathf.Lerp(a.CloudThick, b.CloudThick, t), Mathf.Lerp(a.CloudRise, b.CloudRise, t), Mathf.Lerp(a.Overcast, b.Overcast, t),
            a.Zenith.Lerp(b.Zenith, t), a.Horizon.Lerp(b.Horizon, t), a.CloudLit.Lerp(b.CloudLit, t), a.CloudDark.Lerp(b.CloudDark, t),
            Mathf.Lerp(a.HazeReach, b.HazeReach, t), Mathf.Lerp(a.SkyEnergy, b.SkyEnergy, t));
    }

    private readonly WorldEnvironment _world;
    private readonly DirectionalLight3D _sun;
    private readonly Look _clear;
    private Look _from, _to, _now;
    private float _blend = 1;
    private Vector2 _drift = CalmDrift, _driftTo = CalmDrift, _drifted;
    private GpuParticles3D? _rain;

    /// <summary>How the clouds move in calm air (wu/s along x and z).</summary>
    private static readonly Vector2 CalmDrift = new(3.2f, -2.4f);

    public WeatherLook(WorldEnvironment world, DirectionalLight3D sun)
    {
        _world = world;
        _sun = sun;
        var env = world.Environment;
        _clear = new Look(
            sun.LightColor, sun.LightEnergy, sun.ShadowOpacity, 1.0f, env.AmbientLightEnergy, env.AdjustmentSaturation,
            env.FogLightColor, env.FogDensity, env.FogSkyAffect,
            Cover: 0.62f, ShadowDark: 0.38f, CloudBase: 1200, CloudThick: 420, CloudRise: 0.3f, Overcast: 0,
            Zenith: new Color(0.04f, 0.14f, 0.56f), Horizon: new Color(0.40f, 0.58f, 0.88f),
            CloudLit: new Color(1.55f, 1.5f, 1.45f), CloudDark: new Color(0.36f, 0.41f, 0.50f), HazeReach: 9000, SkyEnergy: 1.0f);
        _from = _to = _now = _clear;
    }

    // Godot needs a parameterless constructor for scripts it may instantiate itself.
    public WeatherLook() : this(new WorldEnvironment { Environment = new Godot.Environment { Sky = new Sky { SkyMaterial = new PanoramaSkyMaterial() } } }, new DirectionalLight3D()) { }

    public Weather Current { get; private set; } = Weather.Mild;

    /// <summary>
    /// How thick the air is where the course is, beside the clear day the game began with (<see cref="RegionLook.Haze"/>):
    /// every kind of weather is that much hazier or clearer. Rain's mist is the rain's own.
    /// </summary>
    public void SetHaze(float haze)
    {
        if (Mathf.IsEqualApprox(haze, _haze)) return;
        _haze = haze;
        if (_everSet) Set(Current, atOnce: true);
    }

    private float _haze = 1;

    private Look For(Weather weather)
    {
        var c = _clear with { FogDensity = _clear.FogDensity * _haze, HazeReach = _clear.HazeReach / Mathf.Sqrt(_haze) };
        return weather switch
        {
            // Fewer, higher clouds; warm light; the horizon lost in haze.
            Weather.Hot => c with
            {
                SunColor = new Color(1.0f, 0.92f, 0.80f), SunEnergy = c.SunEnergy * 1.08f,
                Fog = new Color(0.86f, 0.84f, 0.78f), FogDensity = c.FogDensity * 1.8f,
                Cover = 0.69f, CloudBase = 1900, CloudThick = 380, CloudRise = 0.3f, ShadowDark = 0.3f,
                Zenith = new Color(0.055f, 0.165f, 0.54f), Horizon = new Color(0.58f, 0.67f, 0.80f), HazeReach = 5500,
            },
            // More cloud, flatter and grayer, in cooler light.
            Weather.Cold => c with
            {
                SunColor = new Color(0.90f, 0.95f, 1.0f), SunEnergy = c.SunEnergy * 0.9f, Saturation = c.Saturation * 0.88f,
                Cover = 0.53f, CloudBase = 1000, CloudThick = 320, CloudRise = 0.13f, ShadowDark = 0.34f,
                Zenith = new Color(0.055f, 0.15f, 0.50f), Horizon = new Color(0.45f, 0.59f, 0.83f),
                CloudLit = new Color(1.15f, 1.17f, 1.2f), CloudDark = new Color(0.33f, 0.36f, 0.42f),
            },
            // Overcast: the sun behind cloud (soft, faint shadows), a low gray ceiling, mist hiding the far trees.
            // The clouds' shadows are everywhere at once, so the ground is evenly dim.
            Weather.Wet => c with
            {
                SunColor = new Color(0.86f, 0.89f, 0.93f), SunEnergy = c.SunEnergy * 0.4f, ShadowOpacity = 0.35f,
                PhotoSky = 0.6f, Ambient = c.Ambient * 1.25f, Saturation = c.Saturation * 0.72f,
                Fog = new Color(0.55f, 0.58f, 0.62f), FogDensity = 0.0032f, FogSky = 0.55f,
                Cover = -0.4f, ShadowDark = 0.12f, CloudBase = 600, CloudThick = 380, CloudRise = 0.05f, Overcast = 1,
                Zenith = new Color(0.30f, 0.33f, 0.38f), Horizon = new Color(0.50f, 0.53f, 0.57f),
                CloudLit = new Color(0.82f, 0.84f, 0.88f), CloudDark = new Color(0.44f, 0.46f, 0.50f), HazeReach = 3500,
            },
            _ => c,
        };
    }

    /// <summary>
    /// Sets the weather. The first time, and with <paramref name="atOnce"/>, the look changes on the spot (a new
    /// round); otherwise it comes on over a few seconds.
    /// </summary>
    public void Set(Weather weather, bool atOnce = false)
    {
        bool same = weather == Current && _blend >= 1;
        Current = weather;
        _from = _now;
        _to = For(weather);
        _blend = atOnce || !IsInsideTree() || !_everSet ? 1 : same ? _blend : 0;
        _everSet = true;
        if (_blend >= 1) Show(_now = _to);
        if (weather == Weather.Wet) (_rain ??= BuildRain()).Emitting = true;
        if (_rain != null) _rain.Visible = _rain.Emitting = weather == Weather.Wet;
    }

    private bool _everSet;

    /// <summary>The wind the clouds drift on: the way it blows (a heading, radians; null = calm) and its speed.</summary>
    public void SetWind(double? blowsToward, double mph)
    {
        // Clouds cross the sky faster than the wind at the ground, but slowly enough to watch: 4 wu/s in calm air to 14.
        _driftTo = blowsToward is { } h
            ? new Vector2((float)Math.Sin(h), (float)-Math.Cos(h)) * (4 + 0.5f * (float)Math.Min(mph, 20))
            : CalmDrift;
    }

    private void Show(Look k)
    {
        var env = _world.Environment;
        _sun.LightColor = k.SunColor;
        _sun.LightEnergy = k.SunEnergy;
        _sun.ShadowOpacity = k.ShadowOpacity;
        // (The photograph's sky held the sun and its glare, which lit the shade; the drawn sky's light is made up for that.)
        env.AmbientLightEnergy = k.Ambient * (env.Sky.SkyMaterial is ShaderMaterial ? DrawnSkyAmbient : 1);
        env.AdjustmentSaturation = k.Saturation;
        env.FogLightColor = k.Fog;
        env.FogDensity = k.FogDensity;
        env.FogSkyAffect = k.FogSky;
        if (env.Sky.SkyMaterial is PanoramaSkyMaterial photo) photo.EnergyMultiplier = k.PhotoSky;
        else if (env.Sky.SkyMaterial is ShaderMaterial sky)
        {
            sky.SetShaderParameter("zenith", Rgb(k.Zenith));
            sky.SetShaderParameter("horizon", Rgb(k.Horizon));
            sky.SetShaderParameter("cloud_lit", Rgb(k.CloudLit));
            sky.SetShaderParameter("cloud_dark", Rgb(k.CloudDark));
            sky.SetShaderParameter("sun_glow", Rgb(k.SunColor) * (1 - 0.85f * k.Overcast));
            sky.SetShaderParameter("cloud_thick", k.CloudThick);
            sky.SetShaderParameter("cloud_rise", k.CloudRise);
            sky.SetShaderParameter("overcast", k.Overcast);
            sky.SetShaderParameter("haze_reach", k.HazeReach);
            sky.SetShaderParameter("energy", k.SkyEnergy);
            sky.SetShaderParameter("sun_fill", 2.0f * (1 - k.Overcast));
        }
        // What water mirrors (on every preset, whichever sky is shown).
        RenderingServer.GlobalShaderParameterSet("sky_zenith", Tone(k.Zenith, k.SkyEnergy, 0));
        RenderingServer.GlobalShaderParameterSet("sky_horizon", Tone(k.Horizon, k.SkyEnergy, 0));
        RenderingServer.GlobalShaderParameterSet("sky_cloud", Tone(k.CloudLit.Lerp(k.CloudDark, 0.35f + 0.4f * k.Overcast), k.SkyEnergy, k.Overcast));
        RenderingServer.GlobalShaderParameterSet("ground_wet", k.Overcast);   // (the ground is soaked just when the sky is closed in)
        RenderingServer.GlobalShaderParameterSet("cloud_cover", new Vector4(k.Cover, 0.16f, k.CloudBase, 0));
        RenderingServer.GlobalShaderParameterSet("cloud_shadow", new Vector4(_drifted.X, _drifted.Y, Scenery.CloudTile, k.ShadowDark));
    }

    private static Vector3 Rgb(Color c) => new(c.R, c.G, c.B);
    private static Vector4 Tone(Color c, float energy, float a) => new(c.R * energy, c.G * energy, c.B * energy, a);

    /// <summary>Rain: thin streaks falling through a box around the camera (in world space, so they don't swing with it).</summary>
    private GpuParticles3D BuildRain()
    {
        var drop = new QuadMesh { Size = new Vector2(0.008f, 0.5f) };
        drop.Material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(0.88f, 0.91f, 0.97f, 0.3f),
            BillboardMode = BaseMaterial3D.BillboardModeEnum.FixedY,
            BillboardKeepScale = true,
            // Drops right in front of the lens would be great white bars: they fade out close to the camera.
            DistanceFadeMode = BaseMaterial3D.DistanceFadeModeEnum.PixelAlpha,
            DistanceFadeMinDistance = 2.5f,
            DistanceFadeMaxDistance = 6f,
        };
        var process = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(14, 8, 14),
            Direction = new Vector3(0.08f, -1, 0.03f),
            Spread = 2,
            InitialVelocityMin = 16,
            InitialVelocityMax = 20,
            Gravity = new Vector3(0, -9.8f, 0),
        };
        var rain = new GpuParticles3D
        {
            Amount = 8000,
            Lifetime = 1.3,
            Preprocess = 1.3,
            LocalCoords = false,
            ProcessMaterial = process,
            DrawPass1 = drop,
            Layers = RainLayer,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            VisibilityAabb = new Aabb(new Vector3(-40, -40, -40), new Vector3(80, 60, 80)),
        };
        AddChild(rain);
        return rain;
    }

    /// <summary>Moves the clouds, brings a change of weather on, and keeps the rain around the camera.</summary>
    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _drift = _drift.MoveToward(_driftTo, dt * 1.5f);
        _drifted += _drift * dt;
        // (Kept small: far from zero the pattern's position would lose its fine steps.)
        float wrap = Scenery.CloudTile * 64;
        _drifted = new Vector2(Mathf.PosMod(_drifted.X, wrap), Mathf.PosMod(_drifted.Y, wrap));
        if (_blend < 1)
        {
            _blend = Mathf.Min(1, _blend + dt / BlendSeconds);
            _now = Look.Blend(_from, _to, Mathf.SmoothStep(0, 1, _blend));
        }
        Show(_now);
        if (_rain is not { Emitting: true } rain || GetViewport().GetCamera3D() is not { } camera) return;
        // (A little above the camera, so it falls past the view.)
        rain.GlobalPosition = camera.GlobalPosition + new Vector3(0, 5, 0) - camera.GlobalBasis.Z * 8;
    }
}
