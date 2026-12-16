using Godot;
using GrimesGolf.Core.Course;

namespace GrimesGolf.Game;

/// <summary>Shared look: sky and sun, grass/sand/water materials, flat ground meshes, trees and flags.</summary>
public static class Scenery
{
    /// <summary>
    /// Shared GLSL for grass and sand photo detail (see assets/CREDITS.md). The photo is divided by its own average
    /// color, so it adds blade-level variation to each area's color without changing it. It's sampled twice, the
    /// second time 3.7× larger and turned, so its tiling doesn't show. Needs <c>TURF_VERTEX</c> in vertex() for the
    /// normal map's tangents (UVs are world x/z).
    /// </summary>
    public const string TurfGlsl = """
        uniform sampler2D grass_albedo : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform sampler2D grass_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform sampler2D sand_albedo : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform sampler2D sand_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
        // Close-mown turf (fairways, tees, collars, greens) and the soft sand of a bunker's faces.
        uniform sampler2D fine_albedo : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform sampler2D fine_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform sampler2D face_albedo : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform sampler2D face_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
        vec2 turn(vec2 p) { return mat2(vec2(0.8, 0.6), vec2(-0.6, 0.8)) * p; }
        vec3 photo_detail(sampler2D tex, vec2 p, float tile, float strength) {
            vec3 mean = max(textureLod(tex, vec2(0.5), 12.0).rgb, vec3(0.01));
            vec3 d = mix(texture(tex, p / tile).rgb, texture(tex, turn(p) / (tile * 3.7)).rgb, 0.35) / mean;
            // Large soft light and dark patches (the photo blown up and blurred), as real turf has at a distance.
            float patch = dot(textureLod(tex, turn(p) / 41.0, 6.0).rgb / mean, vec3(1.0 / 3.0));
            return max(mix(vec3(1.0), d, strength) * (1.0 + (patch - 1.0) * 1.5), vec3(0.0));
        }
        vec3 photo_bump(sampler2D tex, vec2 p, float tile) {
            return mix(texture(tex, p / tile).rgb, texture(tex, turn(p) / (tile * 3.7)).rgb, 0.35);
        }
        """;

    /// <summary>
    /// Shared GLSL for what's baked into or lying on the ground: <c>ground_shade_at(world_pos)</c> is the soft shade of
    /// hollows and of the ground under trees (<see cref="GrimesGolf.Core.Course.GroundShade"/>, 1 = full light), and
    /// <c>ground_wet</c> is how soaked the ground is (0 dry to 1 in the rain): wet turf and sand are darker and shinier.
    /// </summary>
    public const string ShadeGlsl = """
        global uniform sampler2D ground_shade : filter_linear, repeat_disable;
        global uniform vec4 ground_shade_box;   // course X and Z of the grid's corner, world units covered along X and Z (0 = no shade)
        global uniform float ground_wet;
        global uniform float ground_detail;     // 0 on the Low preset: none of the close-up extras that cost time
        float ground_shade_at(vec3 world) {
            if (ground_shade_box.z <= 0.0) return 1.0;
            vec2 course = vec2(-world.z, world.x);
            return textureLod(ground_shade, vec2((course.y - ground_shade_box.y) / ground_shade_box.w, (course.x - ground_shade_box.x) / ground_shade_box.z), 0.0).r;
        }
        """;

    /// <summary>Sets the ground's baked shade for the course being shown (null = none: a flat course, the range).</summary>
    public static void SetGroundShade(GrimesGolf.Core.Course.GroundShade? shade)
    {
        EnsureGlobals();
        if (shade == null)
        {
            RenderingServer.GlobalShaderParameterSet("ground_shade_box", Vector4.Zero);
            return;
        }
        var image = Image.CreateFromData(shade.Width, shade.Height, false, Image.Format.L8, shade.Values);
        _shadeTexture = ImageTexture.CreateFromImage(image);
        RenderingServer.GlobalShaderParameterSet("ground_shade", _shadeTexture);
        RenderingServer.GlobalShaderParameterSet("ground_shade_box", new Vector4((float)shade.Min.X, (float)shade.Min.Z,
            (float)(shade.Height * shade.Cell), (float)(shade.Width * shade.Cell)));
    }

    private static Texture2D? _shadeTexture;

    /// <summary>Whether a preset gets the ground's close-up extras (ragged edges between surfaces): not Low, not the iPad.</summary>
    public static void SetGroundDetail(GrimesGolf.Core.Storage.GraphicsQuality q)
    {
        EnsureGlobals();
#if GG_IOS
        bool on = false;
#else
        bool on = q != GrimesGolf.Core.Storage.GraphicsQuality.Low;
#endif
        RenderingServer.GlobalShaderParameterSet("ground_detail", on ? 1f : 0f);
    }

    /// <summary>
    /// Shared GLSL for cloud shadows: soft patches of shade a few hundred world units across, drifting with the wind, so
    /// the course isn't evenly lit. <c>cloud_light(world_pos, TIME, PROJECTION_MATRIX)</c> is 1 in sun and lower under a cloud; things
    /// multiply their albedo by it (the sun is most of the light, so that's close to taking the sun away there).
    /// </summary>
    public const string CloudGlsl = """
        global uniform sampler2D cloud_noise : filter_linear_mipmap, repeat_enable;
        global uniform vec4 cloud_shadow;   // how far the clouds have drifted (x, z; wu), the noise's tile size (wu), darkening under a cloud (0 = off)
        global uniform vec4 cloud_cover;    // the noise level where cloud begins, how soft a shadow's edge is, the height of the clouds' bases (wu)
        global uniform vec4 cloud_sun;      // from a point towards the sun: wu sideways (x, z) for each wu up
        // How much cloud stands over a spot (the sky draws cloud where this is above cloud_cover.x): drifting lumps
        // of two sizes, gathered and thinned by a much bigger copy of the same noise. The noise is one small tile,
        // and from a high tee the sky shows dozens of them, so the copies are turned and scaled by amounts that never
        // line up with the tile, and the big one pushes the small lumps about: no part of the sky comes round again.
        // (cloud_amount_at reads the texture's smaller copies chosen by hand, for the sky: far clouds would shimmer otherwise.)
        float cloud_amount_at(vec2 xz, float lod) {
            vec2 p = (xz - cloud_shadow.xy) / cloud_shadow.z;
            vec2 turned = vec2(0.8 * p.x - 0.6 * p.y, 0.6 * p.x + 0.8 * p.y);
            float broad = textureLod(cloud_noise, turned * 0.173 + vec2(0.37, 0.61), lod).r - 0.5;
            float a = broad * 6.0;
            float lumps = textureLod(cloud_noise, p + vec2(cos(a), sin(a)) * 0.22, lod).r - 0.5;
            float heaps = textureLod(cloud_noise, vec2(0.28 * p.x + 0.96 * p.y, 0.28 * p.y - 0.96 * p.x) * 0.41 + vec2(0.13, 0.71), lod).r - 0.5;
            return 0.5 + lumps * 0.8 + heaps * 0.6 + broad * 0.6;
        }
        float cloud_amount(vec2 xz) {
            vec2 p = (xz - cloud_shadow.xy) / cloud_shadow.z;
            vec2 turned = vec2(0.8 * p.x - 0.6 * p.y, 0.6 * p.x + 0.8 * p.y);
            float broad = texture(cloud_noise, turned * 0.173 + vec2(0.37, 0.61)).r - 0.5;
            float a = broad * 6.0;
            float lumps = texture(cloud_noise, p + vec2(cos(a), sin(a)) * 0.22).r - 0.5;
            float heaps = texture(cloud_noise, vec2(0.28 * p.x + 0.96 * p.y, 0.28 * p.y - 0.96 * p.x) * 0.41 + vec2(0.13, 0.71)).r - 0.5;
            return 0.5 + lumps * 0.8 + heaps * 0.6 + broad * 0.6;
        }
        float cloud_light(vec3 world, float time, mat4 projection) {
            // Not from the overhead map camera (orthographic): shade there would read as features of the hole.
            if (cloud_shadow.w <= 0.0 || projection[3][3] > 0.5) return 1.0;
            // The cloud that shades a spot is the one up the line to the sun.
            vec2 under = world.xz + cloud_sun.xy * (cloud_cover.z - world.y);
            return 1.0 - cloud_shadow.w * smoothstep(cloud_cover.x, cloud_cover.x + cloud_cover.y, cloud_amount(under));
        }
        """;

    /// <summary>Vertex-shader lines giving ground meshes tangents along world x and z (the photo detail's UVs).</summary>
    public const string TurfVertex = """
        TANGENT = normalize(cross(NORMAL, vec3(0.0, 0.0, 1.0)));
        BINORMAL = normalize(cross(TANGENT, NORMAL));
        """;

    /// <summary>How a kind of grass shows the photo detail: tile size (wu), color variation (1 = the photo's own; more exaggerates it) and bumpiness.</summary>
    public enum Turf { Rough, Fairway, Green }

    public static (float Tile, float Detail, float Bump) TurfLook(Turf t) => t switch
    {
        Turf.Green => (0.9f, 0.7f, 0.35f),
        Turf.Fairway => (1.5f, 1.3f, 0.8f),
        _ => (2.2f, 1.6f, 1.2f),
    };

    private static Texture2D? _grassAlbedo, _grassNormal, _sandAlbedo, _sandNormal, _fineAlbedo, _fineNormal, _faceAlbedo, _faceNormal;

    /// <summary>Gives a material using <see cref="TurfGlsl"/> its photo textures (loaded once).</summary>
    public static void SetTurfTextures(ShaderMaterial m)
    {
        _grassAlbedo ??= GD.Load<Texture2D>("res://assets/ground/grass_color.jpg");
        _grassNormal ??= GD.Load<Texture2D>("res://assets/ground/grass_normal.jpg");
        _sandAlbedo ??= GD.Load<Texture2D>("res://assets/ground/sand_color.jpg");
        _sandNormal ??= GD.Load<Texture2D>("res://assets/ground/sand_normal.jpg");
        m.SetShaderParameter("grass_albedo", _grassAlbedo);
        m.SetShaderParameter("grass_normal", _grassNormal);
        m.SetShaderParameter("sand_albedo", _sandAlbedo);
        m.SetShaderParameter("sand_normal", _sandNormal);
        m.SetShaderParameter("fine_albedo", _fineAlbedo ??= GD.Load<Texture2D>("res://assets/ground/fine_color.jpg"));
        m.SetShaderParameter("fine_normal", _fineNormal ??= GD.Load<Texture2D>("res://assets/ground/fine_normal.jpg"));
        m.SetShaderParameter("face_albedo", _faceAlbedo ??= GD.Load<Texture2D>("res://assets/ground/sandface_color.jpg"));
        m.SetShaderParameter("face_normal", _faceNormal ??= GD.Load<Texture2D>("res://assets/ground/sandface_normal.jpg"));
    }

    /// <summary>The native grounds' own photo sets in <c>assets/ground</c>, in the order of their layers in <see cref="NativePhotos"/>: the desert floor, pine straw, dune sand (waste sand), marsh.</summary>
    public static readonly string[] NativeLayers = ["desert", "straw", "dune", "marsh"];

    private static (Texture2DArray Albedo, Texture2DArray Normal, Vector3[] Means)? _nativePhotos;
    private static bool _nativeTried;

    /// <summary>
    /// The native grounds' photos as two texture arrays (colors and normals, a layer each), so the terrain's shader
    /// takes two samplers for the four sets rather than eight. Made once, the first time a course with native ground
    /// is drawn (about 11 MB of video memory: 1K, compressed as the other ground photos are), and null where they
    /// can't be read back (the headless renderer): the ground then borrows the sand and grass photos as before.
    /// <c>Means</c> are the color photos' average colors (linear): the photos only lighten and darken the ground's own
    /// colors round these. (Worked out here and not read from the photos' smallest mipmap, which is compressed to so few
    /// colors that the marsh came out orange.)
    /// </summary>
    public static (Texture2DArray Albedo, Texture2DArray Normal, Vector3[] Means)? NativePhotos()
    {
        if (_nativeTried) return _nativePhotos;
        _nativeTried = true;
        var means = new Vector3[NativeLayers.Length];
        if (Layers("color", means) is { } albedo && Layers("normal", null) is { } normal) _nativePhotos = (albedo, normal, means);
        else GD.Print("Native ground photos: not loaded; borrowing the sand and grass photos.");
        return _nativePhotos;

        static Texture2DArray? Layers(string map, Vector3[]? means)
        {
            var images = new Godot.Collections.Array<Image>();
            foreach (var name in NativeLayers)
            {
                var image = GD.Load<Texture2D>($"res://assets/ground/{name}_{map}.jpg")?.GetImage();
                if (image == null || image.IsEmpty()) return null;
                images.Add(image);
                if (means != null) means[images.Count - 1] = Mean(image);
            }
            // Imported alike, they share one compressed format; if not, one plain format for all.
            if (images.Any(i => i.GetFormat() != images[0].GetFormat() || i.GetSize() != images[0].GetSize() || i.HasMipmaps() != images[0].HasMipmaps()))
                foreach (var i in images)
                {
                    if (i.IsCompressed()) i.Decompress();
                    i.Convert(Image.Format.Rgba8);
                    i.Resize(1024, 1024);
                    i.GenerateMipmaps();
                }
            var array = new Texture2DArray();
            return array.CreateFromImages(images) == Error.Ok ? array : null;
        }

        // The average as the mipmaps have it (of the stored values, then made linear), so the ground keeps its color far off.
        static Vector3 Mean(Image image)
        {
            var plain = (Image)image.Duplicate();
            if (plain.IsCompressed()) plain.Decompress();
            plain.ClearMipmaps();
            plain.Convert(Image.Format.Rgb8);
            var data = plain.GetData();
            double r = 0, g = 0, b = 0;
            for (int i = 0; i + 2 < data.Length; i += 3) { r += data[i]; g += data[i + 1]; b += data[i + 2]; }
            double n = data.Length / 3 * 255.0;
            var c = new Color((float)(r / n), (float)(g / n), (float)(b / n)).SrgbToLinear();
            return new Vector3(c.R, c.G, c.B);
        }
    }

    /// <summary>Tile size (wu) of the raked-sand photo.</summary>
    public const float SandTile = 3.5f;

    private const string GrassShader = """
        shader_type spatial;
        render_mode cull_disabled;
        uniform vec3 base_color : source_color;
        uniform vec3 alt_color : source_color;
        uniform float stripe_width = 0.0;
        uniform float noise_scale = 0.12;
        uniform float turf_tile = 2.2;
        uniform float turf_detail = 0.9;
        uniform float turf_bump = 1.0;
        uniform float fine = 0.0;   // 1: close-mown turf (fairways, tees, greens) has its own photo
        // The open cup on the current green: x, z (world) and radius; radius 0 = none. Ground inside it isn't drawn.
        global uniform vec4 cup_hole;
        varying vec3 world_pos;
        """ + TurfGlsl + CloudGlsl + ShadeGlsl + """
        void vertex() {
            world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
        """ + TurfVertex + """
        }
        float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
        float noise(vec2 p) {
            vec2 i = floor(p); vec2 f = fract(p); f = f * f * (3.0 - 2.0 * f);
            return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
        }
        void fragment() {
            if (cup_hole.w > 0.0 && distance(world_pos.xz, cup_hole.xy) < cup_hole.w) discard;
            float n = noise(world_pos.xz * noise_scale) * 0.6 + noise(world_pos.xz * noise_scale * 5.0) * 0.4;
            vec3 c = mix(base_color, alt_color, n);
            if (stripe_width > 0.0) {
                float s = step(0.5, fract(world_pos.z / (2.0 * stripe_width)));
                c *= mix(0.9, 1.07, s);
            }
            vec3 detail = fine > 0.5 ? photo_detail(fine_albedo, world_pos.xz, turf_tile, turf_detail) : photo_detail(grass_albedo, world_pos.xz, turf_tile, turf_detail);
            ALBEDO = c * detail * cloud_light(world_pos, TIME, PROJECTION_MATRIX) * ground_shade_at(world_pos) * mix(1.0, 0.74, ground_wet);
            NORMAL_MAP = fine > 0.5 ? photo_bump(fine_normal, world_pos.xz, turf_tile) : photo_bump(grass_normal, world_pos.xz, turf_tile);
            NORMAL_MAP_DEPTH = turf_bump;
            ROUGHNESS = mix(0.9, 0.52, ground_wet);
            SPECULAR = mix(0.25, 0.4, ground_wet);
        }
        """;

    /// <summary>
    /// The look of the region being drawn (<see cref="Regions"/>): the course's while its world is built, and the
    /// first one (the Southeast's) for the range and everything else. Set with <see cref="UseRegion"/>.
    /// </summary>
    public static RegionLook Look { get; private set; } = Regions.Look(Region.Southeast);

    public static Color ColorOf(Rgb c) => new(c.R, c.G, c.B);

    public static Color Rough => ColorOf(Look.Rough);
    public static Color RoughAlt => ColorOf(Look.RoughAlt);
    public static Color DeepRough => ColorOf(Look.DeepRough);
    public static Color DeepRoughAlt => ColorOf(Look.DeepRoughAlt);

    /// <summary>A shape grown by <paramref name="d"/> world units, the same growth <see cref="Hole.Within"/> uses for lies.</summary>
    public static Shape Grown(Shape shape, double d) => shape switch
    {
        Ellipse e => e with { RadiusX = e.RadiusX + d, RadiusZ = e.RadiusZ + d },
        Polygon p => new Polygon(Grow(p.Points, d)),
        Strip s => new Strip(s.Points, s.Width + 2 * d),
        _ => shape,
    };

    /// <summary>
    /// The first cut of rough (the band beyond which is deep rough) around a hole's fairways, mapped tees and greens,
    /// as shapes to draw over the deep-rough ground. See also <see cref="TeeCut"/>.
    /// </summary>
    public static IEnumerable<Shape> FirstCut(Hole h) =>
        h.Fairways.Concat(h.Tees).Select(s => Grown(s, Hole.FirstCutWidth))
            .Concat(h.Greens.Select(g => Grown(g, Hole.FringeWidth + Hole.FirstCutWidth)));

    /// <summary>The first cut around the hole's tee point (which counts as tee within <see cref="Hole.TeeBoxRadius"/>).</summary>
    public static Shape TeeCut(Hole h) => new Ellipse(h.Tee, Hole.TeeBoxRadius + Hole.FirstCutWidth, Hole.TeeBoxRadius + Hole.FirstCutWidth);
    public static Color Fairway => ColorOf(Look.Fairway);
    public static Color FairwayAlt => ColorOf(Look.FairwayAlt);
    public static Color Green => ColorOf(Look.Green);
    public static Color GreenAlt => ColorOf(Look.GreenAlt);

    /// <summary>
    /// Turns the scenery to a course's region before its world is built (null = the range, or a test hole: the first
    /// look): the turf and land colors, and the sun as high as it stands at that latitude. The haze is the weather's
    /// (<see cref="WeatherLook.SetHaze"/>).
    /// </summary>
    public static void UseRegion(Course? course, DirectionalLight3D sun)
    {
        Look = Regions.Look(course?.Region ?? Region.Southeast);
        ModelTrees.UseRegion(course?.Region ?? Region.Southeast, course?.Frame is { } spot ? (spot.Lat0, spot.Lon0) : null);
        float height = course?.Frame is { } at ? (float)Regions.SunHeight(at.Lat0) : -PhotographedSun.X;
        if (Mathf.IsEqualApprox(-SunRotationDegrees.X, height)) return;
        SunRotationDegrees = new Vector3(-height, PhotographedSun.Y, 0);
        sun.RotationDegrees = SunRotationDegrees;
        var shines = SunShines;
        SkyDome.Material.SetShaderParameter("sun_dir", -shines);
        RenderingServer.GlobalShaderParameterSet("cloud_sun", new Vector4(-shines.X / -shines.Y, -shines.Z / -shines.Y, 0, 0));
    }

    /// <summary>
    /// Photographed sky (a CC0 "pure sky" panorama with real clouds, see assets/CREDITS.md). It also lights the scene:
    /// ambient light and reflections come from it.
    /// </summary>
    internal const string SkyPanorama = "res://assets/sky/kloofendal_48d_partly_cloudy_puresky_4k.hdr";

    /// <summary>
    /// The sun in <see cref="SkyPanorama"/> is 48° up; turning the sky half way round puts it behind and to the left of
    /// the range tee (looking down -Z). The directional light shines from the same place, so shadows match the sky.
    /// </summary>
    private static readonly Vector3 SkyRotation = new(0, Mathf.Pi, 0), PhotographedSun = new(-48, -34.2f, 0);

    /// <summary>Where the sun is now: the photograph's place, or lower or higher by the course's latitude (<see cref="UseRegion"/>; the photograph, on the Low preset, keeps its own).</summary>
    private static Vector3 SunRotationDegrees = PhotographedSun;

    /// <summary>The size (wu) of one tile of the cloud pattern: clouds and their shadows are a few hundred wu across.</summary>
    public const float CloudTile = 1400;

    /// <summary>The way sunlight travels (a unit vector, pointing down and away from the sun).</summary>
    public static Vector3 SunShines => Basis.FromEuler(SunRotationDegrees * Mathf.Pi / 180) * Vector3.Forward;

    /// <summary>
    /// Sets the sky a preset draws: the drawn one with moving clouds (<see cref="SkyDome"/>), or the photograph.
    /// Either way the sun is in the same place.
    /// </summary>
    public static void UseSky(Godot.Environment env, GrimesGolf.Core.Storage.GraphicsQuality q)
    {
        bool drawn = SkyDome.UsedOn(q);
        if (drawn)
        {
            SkyDome.Material.SetShaderParameter("steps", SkyDome.Steps(q));
            if (env.Sky.SkyMaterial != SkyDome.Material) env.Sky.SkyMaterial = SkyDome.Material;
        }
        else if (env.Sky.SkyMaterial is not PanoramaSkyMaterial)
            env.Sky.SkyMaterial = _panorama ??= new PanoramaSkyMaterial { Panorama = GD.Load<Texture2D>(SkyPanorama), EnergyMultiplier = 1.0f };
        env.SkyRotation = drawn ? Vector3.Zero : SkyRotation;
        // The drawn sky changes all the time: its lighting is redone a little each frame, never all at once.
        env.Sky.ProcessMode = drawn ? Sky.ProcessModeEnum.Incremental : Sky.ProcessModeEnum.Automatic;
    }

    private static PanoramaSkyMaterial? _panorama;

    /// <summary>The way shadows fall along the ground, away from the sun (a horizontal unit vector).</summary>
    public static Vector3 ShadowFalls
    {
        get
        {
            var shines = Basis.FromEuler(SunRotationDegrees * Mathf.Pi / 180) * Vector3.Forward;
            return new Vector3(shines.X, 0, shines.Z).Normalized();
        }
    }

    /// <summary>Adds the sky, its lighting and the sun; <see cref="Graphics"/> sets their quality.</summary>
    public static (WorldEnvironment World, DirectionalLight3D Sun) AddSkyAndSun(Node3D parent)
    {
        EnsureGlobals();
        var sky = _panorama ??= new PanoramaSkyMaterial { Panorama = GD.Load<Texture2D>(SkyPanorama), EnergyMultiplier = 1.0f };
        var world = new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Sky,
                Sky = new Sky { SkyMaterial = sky, RadianceSize = Sky.RadianceSizeEnum.Size256 },
                SkyRotation = SkyRotation,
                AmbientLightSource = Godot.Environment.AmbientSource.Sky,
                AmbientLightEnergy = 0.55f,
                ReflectedLightSource = Godot.Environment.ReflectionSource.Sky,
                TonemapMode = Godot.Environment.ToneMapper.Agx,
                TonemapExposure = 0.9f,
                SsaoEnabled = true,
                SsaoRadius = 1.5f,
                SsaoIntensity = 1.6f,
                GlowEnabled = true,
                GlowIntensity = 0.3f,
                GlowBloom = 0.02f,
                // Distance haze tinted by the sky behind it (aerial perspective), not painted over the sky itself.
                FogEnabled = true,
                FogLightColor = new Color(0.74f, 0.82f, 0.90f),
                // (Thin enough that the hills a few kilometers off still show through it.)
                FogDensity = 0.0003f,
                FogAerialPerspective = 0.6f,
                FogSkyAffect = 0.0f,
                AdjustmentEnabled = true,
                AdjustmentSaturation = 1.15f,
                AdjustmentColorCorrection = Grade(),
            },
        };
        var sun = new DirectionalLight3D
        {
            RotationDegrees = SunRotationDegrees,
            LightColor = new Color(1.0f, 0.96f, 0.90f),
            LightEnergy = 1.4f,
            LightAngularDistance = 0.5f,
            ShadowEnabled = true,
            ShadowBlur = 1.2f,
            DirectionalShadowMaxDistance = 250,
        };
        parent.AddChild(world);
        parent.AddChild(sun);
        return (world, sun);
    }

    /// <summary>
    /// The color grade (a 3D lookup applied after tone mapping): a touch of contrast, shadows a little cool and
    /// highlights a little warm, the afternoon-broadcast look.
    /// </summary>
    private static ImageTexture3D Grade()
    {
        const int n = 32;
        var slices = new Godot.Collections.Array<Image>();
        for (int b = 0; b < n; b++)
        {
            var img = Image.CreateEmpty(n, n, false, Image.Format.Rgb8);
            for (int g = 0; g < n; g++)
                for (int r = 0; r < n; r++)
                {
                    var c = new Vector3(r, g, b) / (n - 1);
                    float l = c.Dot(new Vector3(0.2126f, 0.7152f, 0.0722f));
                    // Gentle S-curve on each channel.
                    var s = c * c * (new Vector3(3, 3, 3) - 2 * c);
                    c = c.Lerp(s, 0.18f);
                    c += (1 - l) * (1 - l) * new Vector3(-0.012f, 0.0f, 0.018f) + l * l * new Vector3(0.022f, 0.008f, -0.02f);
                    img.SetPixel(r, g, new Color(Mathf.Clamp(c.X, 0, 1), Mathf.Clamp(c.Y, 0, 1), Mathf.Clamp(c.Z, 0, 1)));
                }
            slices.Add(img);
        }
        var lut = new ImageTexture3D();
        lut.Create(Image.Format.Rgb8, n, n, n, false, slices);
        return lut;
    }

    /// <summary>Visual cup: larger than regulation so it reads on screen; the ball is drawn in real proportion to it.</summary>
    public const float CupRadius = 0.085f;
    /// <summary>Height of the green surface (greens are layered just above the other ground).</summary>
    public const float GreenTop = 0.09f;

    private static bool _globalsAdded;

    /// <summary>Opens the cup at <paramref name="at"/> (Godot coordinates) in every grass surface, or closes it (null).</summary>
    public static void SetCupHole(Vector3? at)
    {
        EnsureGlobals();
        RenderingServer.GlobalShaderParameterSet("cup_hole", at is { } p ? new Vector4(p.X, p.Z, 0, CupRadius) : Vector4.Zero);
    }

    /// <summary>Shader globals every grass surface reads: the open cup and the cloud shadows.</summary>
    private static void EnsureGlobals()
    {
        if (_globalsAdded) return;
        _globalsAdded = true;
        RenderingServer.GlobalShaderParameterAdd("cup_hole", RenderingServer.GlobalShaderParameterType.Vec4, Vector4.Zero);
        _shadeTexture = ImageTexture.CreateFromImage(Image.CreateFromData(1, 1, false, Image.Format.L8, [255]));
        RenderingServer.GlobalShaderParameterAdd("ground_shade", RenderingServer.GlobalShaderParameterType.Sampler2D, _shadeTexture);
        RenderingServer.GlobalShaderParameterAdd("ground_shade_box", RenderingServer.GlobalShaderParameterType.Vec4, Vector4.Zero);
        RenderingServer.GlobalShaderParameterAdd("ground_wet", RenderingServer.GlobalShaderParameterType.Float, 0f);
        RenderingServer.GlobalShaderParameterAdd("ground_detail", RenderingServer.GlobalShaderParameterType.Float, 0f);
        RenderingServer.GlobalShaderParameterAdd("sky_zenith", RenderingServer.GlobalShaderParameterType.Vec4, new Vector4(0.085f, 0.20f, 0.52f, 0));
        RenderingServer.GlobalShaderParameterAdd("sky_horizon", RenderingServer.GlobalShaderParameterType.Vec4, new Vector4(0.50f, 0.64f, 0.84f, 0));
        RenderingServer.GlobalShaderParameterAdd("sky_cloud", RenderingServer.GlobalShaderParameterType.Vec4, new Vector4(1.2f, 1.2f, 1.2f, 0));
        ModelTrees.EnsureGlobals();   // (the wind, which water shares with the trees)
        // Big soft blobs (a tileable noise, thresholded in CloudGlsl) drifting at 4 wu/s, about a third of the ground shaded.
        var noise = new NoiseTexture2D
        {
            Width = 256, Height = 256, Seamless = true, GenerateMipmaps = true,
            Noise = new FastNoiseLite { NoiseType = FastNoiseLite.NoiseTypeEnum.Simplex, Frequency = 0.0055f, FractalOctaves = 3 },
        };
        RenderingServer.GlobalShaderParameterAdd("cloud_noise", RenderingServer.GlobalShaderParameterType.Sampler2D, noise);
        RenderingServer.GlobalShaderParameterAdd("cloud_shadow", RenderingServer.GlobalShaderParameterType.Vec4, new Vector4(0, 0, CloudTile, 0.38f));
        RenderingServer.GlobalShaderParameterAdd("cloud_cover", RenderingServer.GlobalShaderParameterType.Vec4, new Vector4(0.5f, 0.16f, 1200, 0));
        var shines = SunShines;
        RenderingServer.GlobalShaderParameterAdd("cloud_sun", RenderingServer.GlobalShaderParameterType.Vec4, new Vector4(-shines.X / -shines.Y, -shines.Z / -shines.Y, 0, 0));
    }

    public static ShaderMaterial Grass(Color baseColor, Color alt, float stripeWidth, Turf turf = Turf.Rough)
    {
        EnsureGlobals();
        var m = new ShaderMaterial { Shader = new Shader { Code = GrassShader } };
        m.SetShaderParameter("base_color", baseColor);
        m.SetShaderParameter("alt_color", alt);
        m.SetShaderParameter("stripe_width", stripeWidth);
        var (tile, detail, bump) = TurfLook(turf);
        m.SetShaderParameter("turf_tile", tile);
        m.SetShaderParameter("turf_detail", detail);
        m.SetShaderParameter("turf_bump", bump);
        m.SetShaderParameter("fine", turf == Turf.Rough ? 0f : 1f);
        SetTurfTextures(m);
        return m;
    }

    private const string OverlayShader = """
        shader_type spatial;
        render_mode unshaded, cull_disabled, depth_draw_never, shadows_disabled;
        uniform float opacity = 1.0;
        global uniform vec4 cup_hole;
        varying vec3 world_pos;
        void vertex() { world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }
        void fragment() {
            if (cup_hole.w > 0.0 && distance(world_pos.xz, cup_hole.xy) < cup_hole.w) discard;
            ALBEDO = COLOR.rgb;
            ALPHA = COLOR.a * opacity;
        }
        """;

    /// <summary>Unshaded, see-through, vertex-colored: for read-outs laid on the ground (kept out of the open cup).</summary>
    public static ShaderMaterial Overlay(float opacity)
    {
        EnsureGlobals();
        var m = new ShaderMaterial { Shader = new Shader { Code = OverlayShader } };
        m.SetShaderParameter("opacity", opacity);
        return m;
    }

    /// <summary>Bunker sand color; the raked-sand photo adds its texture.</summary>
    public static readonly Color SandColor = new(0.87f, 0.80f, 0.60f);

    public static StandardMaterial3D Sand() => new()
    {
        AlbedoColor = SandColor,
        AlbedoTexture = GD.Load<Texture2D>("res://assets/ground/sand_color.jpg"),
        NormalEnabled = true,
        NormalTexture = GD.Load<Texture2D>("res://assets/ground/sand_normal.jpg"),
        NormalScale = 0.8f,
        Uv1Triplanar = true,
        Uv1WorldTriplanar = true,
        Uv1Scale = Vector3.One / SandTile,
        TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
        Roughness = 1, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
    };

    /// <summary>Cart path concrete, weathered light gray.</summary>
    public static readonly Color Concrete = new(0.66f, 0.65f, 0.61f);

    /// <summary>Cart path concrete for the flat test holes (the terrain shader draws its own).</summary>
    public static StandardMaterial3D CartPath() => new() { AlbedoColor = Concrete, Roughness = 0.85f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };

    /// <summary>Open water colors: deep and dark (the sky's reflection does most of the work), and the silty shallows.</summary>
    public static readonly Color WaterDeep = new(0.035f, 0.11f, 0.13f), WaterShallow = new(0.20f, 0.30f, 0.24f);

    /// <summary>
    /// Shared GLSL for moving water: ripples as a normal map (tangent x = world x, y = world z; needs
    /// <c>TURF_VERTEX</c>-style tangents) from a few traveling waves plus wind-blown noise, calmed with distance so
    /// far water doesn't shimmer.
    /// </summary>
    public const string WaterGlsl = """
        global uniform vec4 scenery_wind;   // the way the wind blows (x, z), its speed (mph)
        global uniform vec4 sky_zenith;     // the sky's colors as the weather has them, for water to reflect
        global uniform vec4 sky_horizon;
        global uniform vec4 sky_cloud;      // sunlit cloud (rgb); 1 under a closed-in sky (a)
        float water_hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
        float water_noise(vec2 p) {
            vec2 i = floor(p); vec2 f = fract(p); f = f * f * (3.0 - 2.0 * f);
            return mix(mix(water_hash(i), water_hash(i + vec2(1, 0)), f.x), mix(water_hash(i + vec2(0, 1)), water_hash(i + vec2(1, 1)), f.x), f.y);
        }
        // Smooth noise without a grid in it (the clouds' texture, read small; needs CloudGlsl).
        float water_grain(vec2 p) { return textureLod(cloud_noise, p, 0.0).r; }
        float water_height(vec2 p, float t) {
            // The wind raises a chop that runs before it: a breath leaves the water nearly glassy, 20 mph roughens it.
            float blow = clamp(scenery_wind.z / 12.0, 0.2, 1.7);
            vec2 run = scenery_wind.xy * t * (0.25 + 0.45 * blow);
            return (sin(dot(p, vec2(0.82, 0.57)) * 1.7 + t * 1.3) * 0.5
                 + sin(dot(p, vec2(-0.45, 0.89)) * 2.9 + t * 1.9) * 0.3
                 + sin(dot(p, vec2(0.97, -0.24)) * 5.3 + t * 2.7) * 0.15) * (0.55 + 0.45 * blow)
                 + ((water_grain((p - run) / 5.3) - 0.5) * 0.9
                 + (water_grain((p - run * 1.3) / 1.7 + 0.37) - 0.5) * 0.3) * blow * 1.6;
        }
        // Rings spreading from raindrops (as a slope): each cell of a grid has a drop now and then, somewhere in it.
        vec2 rain_rings(vec2 p, float t) {
            vec2 sum = vec2(0.0);
            for (int k = 0; k < 2; k++) {
                vec2 q = p * (k == 0 ? 1.9 : 2.7) + float(k) * 17.3;
                vec2 cell = floor(q);
                float h = water_hash(cell + float(k) * 7.0);
                float life = fract(t * (0.8 + 0.3 * h) + h * 5.0);
                vec2 d = fract(q) - 0.5 - (vec2(water_hash(cell + 3.1), water_hash(cell + 9.7)) - 0.5) * 0.4;
                float r = length(d), front = life * 0.42;
                float ring = sin((r - front) * 55.0) * smoothstep(0.07, 0.0, abs(r - front)) * (1.0 - life) * (1.0 - life);
                sum += d / max(r, 0.001) * ring;
            }
            return sum;
        }
        // The surface's slope (x, z), calmed with distance so far water doesn't shimmer. Needs ShadeGlsl (ground_wet).
        vec2 water_slope(vec2 p, float t) {
            const float e = 0.04;
            float h = water_height(p, t);
            vec2 slope = vec2(water_height(p + vec2(e, 0.0), t) - h, water_height(p + vec2(0.0, e), t) - h) / e;
            float calm = 1.0 / (1.0 + length(fwidth(p)) * 6.0);
            if (ground_wet > 0.01) slope += rain_rings(p, t) * 6.0 * ground_wet * calm;
            return slope * 0.06 * calm;
        }
        vec3 water_normal(vec2 p, float t) {
            return normalize(vec3(-water_slope(p, t), 1.0)) * 0.5 + 0.5;
        }
        // What the water mirrors along a direction (pointing up and away from it): the sky's own colors and the clouds
        // that are really up there (CloudGlsl), and low down the dark of the woods around the course, so a pond in
        // front of trees isn't sky-blue to its far bank. This is the reflection on every preset; nothing on screen is
        // needed for it.
        vec3 water_mirror(vec3 world, vec3 r) {
            float up = clamp(r.y, 0.0, 1.0);
            vec3 c = mix(sky_horizon.rgb, sky_zenith.rgb, pow(up, 0.45));
            vec2 over = world.xz + r.xz * (cloud_cover.z / (up + 0.05));
            float cloud = smoothstep(cloud_cover.x - 0.03, cloud_cover.x + 0.2, cloud_amount(over));
            // (Clouds low in the reflection are far off and hazed, as in the sky.)
            c = mix(c, mix(sky_cloud.rgb, sky_horizon.rgb, 0.35 + 0.5 * (1.0 - smoothstep(0.05, 0.4, up))), cloud * mix(0.85, 1.0, sky_cloud.a));
            vec3 woods = vec3(0.035, 0.07, 0.03) * (0.5 + dot(sky_horizon.rgb, vec3(0.6)));
            return mix(c, woods, (1.0 - smoothstep(0.035, 0.13, up)) * 0.88);
        }
        """;

    private const string WaterShader = """
        shader_type spatial;
        // (The sky's light on water is its reflection, which this shader makes itself: see water_mirror.)
        render_mode blend_mix, cull_disabled, depth_draw_always, ambient_light_disabled;
        uniform vec3 deep_color : source_color;
        uniform vec3 shallow_color : source_color;
        // 1 = see the bed through shallow water (needs real ground under it); 0 = opaque (the flat test holes).
        uniform float see_through = 1.0;
        uniform sampler2D depth_tex : hint_depth_texture, filter_nearest;
        varying vec3 world_pos;
        """ + CloudGlsl + ShadeGlsl + WaterGlsl + """
        void vertex() {
            world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
            TANGENT = vec3(1.0, 0.0, 0.0);
            BINORMAL = vec3(0.0, 0.0, 1.0);
        }
        void fragment() {
            float depth = 4.0;
            if (see_through > 0.5) {
                // Water depth under this point: the ground behind it along the view ray, turned to vertical.
                vec4 bed = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, texture(depth_tex, SCREEN_UV).r, 1.0);
                bed.xyz /= bed.w;
                vec3 ray = normalize(VERTEX);
                float along = (VERTEX.z - bed.z) / max(-ray.z, 0.05);
                depth = max(along, 0.0) * abs(dot(ray, normalize((VIEW_MATRIX * vec4(0.0, 1.0, 0.0, 0.0)).xyz)));
            }
            // Clear over the shallows, where the bed shows; green then dark as it deepens.
            float murk = 1.0 - exp(-depth * 1.5);
            vec2 slope = water_slope(world_pos.xz, TIME);
            // Where the water thins out on the bank it laps: small waves running in to the edge.
            float edge = 1.0 - smoothstep(0.0, 0.35, depth);
            slope += vec2(0.8, 0.6) * sin(depth * 38.0 + TIME * 2.4 + water_noise(world_pos.xz * 0.7) * 6.0) * edge * 0.035;
            NORMAL_MAP = normalize(vec3(-slope, 1.0)) * 0.5 + 0.5;
            vec3 n = normalize(vec3(-slope.x, 1.0, -slope.y));
            vec3 eye = normalize(CAMERA_POSITION_WORLD - world_pos);
            float fresnel = 0.02 + 0.98 * pow(1.0 - clamp(dot(n, eye), 0.0, 1.0), 5.0);
            vec3 mirrored = reflect(-eye, n);
            mirrored.y = abs(mirrored.y);
            vec3 mirror = water_mirror(world_pos, mirrored) * cloud_light(world_pos, TIME, PROJECTION_MATRIX);
            // A thin, broken line of foam where the water meets the bank.
            float foam = (1.0 - smoothstep(0.0, 0.1, depth)) * smoothstep(0.42, 0.62, water_grain(world_pos.xz / 2.3 + vec2(TIME * 0.02, -TIME * 0.013)));
            vec3 body = mix(mix(shallow_color, deep_color, murk), vec3(0.75, 0.78, 0.74), foam * 0.6);
            ALBEDO = body;
            float alpha = clamp(mix(0.25, 0.96, murk) + foam * 0.4, 0.0, 1.0);
            alpha = mix(alpha, 1.0, fresnel) * smoothstep(0.0, 0.03, depth);
            ALPHA = alpha;
            // The sky's light: its glow inside the water, and its picture on the surface.
            EMISSION = body * sky_horizon.rgb * 0.45 * (1.0 - fresnel) + mirror * fresnel * (1.0 - foam * 0.6);
            ROUGHNESS = mix(0.05, 0.4, foam);
            SPECULAR = 0.5;
        }
        """;

    /// <summary>
    /// Open water: rippling, reflecting the sky, darker with depth. <paramref name="seeThrough"/> shows the bed through
    /// the shallows and a soft shoreline (for water surfaces over real ground).
    /// </summary>
    public static ShaderMaterial Water(bool seeThrough = false)
    {
        var m = new ShaderMaterial { Shader = new Shader { Code = WaterShader } };
        m.SetShaderParameter("deep_color", WaterDeep);
        m.SetShaderParameter("shallow_color", WaterShallow);
        m.SetShaderParameter("see_through", seeThrough ? 1f : 0f);
        return m;
    }

    /// <summary>Hole coordinates (X forward, Z right) to Godot (-Z forward, X right).</summary>
    public static Vector3 ToGodot(P2 p, float y = 0) => new((float)p.Z, y, (float)-p.X);

    /// <summary>A flat filled polygon (any simple outline, concave included).</summary>
    public static MeshInstance3D Flat(IReadOnlyList<P2> outline, float y, Material material)
    {
        // Wind every triangle the same way so the faces point up (otherwise they're lit from below and look dark).
        static double Cross(P2 a, P2 b, P2 c) => (b.X - a.X) * (c.Z - a.Z) - (b.Z - a.Z) * (c.X - a.X);
        var tris = Geometry2D.TriangulatePolygon(outline.Select(p => new Vector2((float)p.X, (float)p.Z)).ToArray());
        if (tris.Length == 0)
        {
            // Not a simple polygon (e.g. self-touching); fall back to a fan around the centroid.
            var fan = outline.Append(new P2(outline.Average(p => p.X), outline.Average(p => p.Z))).ToList();
            outline = fan;
            tris = Enumerable.Range(0, fan.Count - 1).SelectMany(i => new[] { fan.Count - 1, i, (i + 1) % (fan.Count - 1) }).ToArray();
        }

        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        for (int i = 0; i + 2 < tris.Length; i += 3)
        {
            P2 a = outline[tris[i]], b = outline[tris[i + 1]], c = outline[tris[i + 2]];
            if (Cross(a, b, c) < 0) (b, c) = (c, b);
            foreach (var p in new[] { a, b, c }) { st.SetNormal(Vector3.Up); st.AddVertex(ToGodot(p, y)); }
        }
        return new MeshInstance3D { Mesh = st.Commit(), MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
    }

    /// <summary>
    /// The outline pushed out by <paramref name="d"/> world units (fringes, the first cut): rounded around the corners that
    /// point out, miterd into the ones that point in, so it matches the "within d" the lie rules use.
    /// </summary>
    public static List<P2> Grow(IReadOnlyList<P2> pts, double d)
    {
        double area = 0;
        for (int i = 0, j = pts.Count - 1; i < pts.Count; j = i++) area += pts[j].X * pts[i].Z - pts[i].X * pts[j].Z;
        double sign = area >= 0 ? 1 : -1;
        P2 Normal(P2 a, P2 b)
        {
            var e = b - a; double len = Math.Max(e.Length, 1e-9);
            return new P2(e.Z / len, -e.X / len) * sign;
        }
        var result = new List<P2>(pts.Count);
        for (int i = 0; i < pts.Count; i++)
        {
            P2 prev = pts[(i + pts.Count - 1) % pts.Count], cur = pts[i], next = pts[(i + 1) % pts.Count];
            P2 n1 = Normal(prev, cur), n2 = Normal(cur, next);
            // Growing outward around a corner that points out: an arc, as everything within d of the corner is (the
            // lie rules measure distance, so this is where they put the edge too).
            bool convex = (next - cur).X * n1.X + (next - cur).Z * n1.Z < 0;
            if (d > 0 && convex)
            {
                double a1 = Math.Atan2(n1.Z, n1.X), turn = Math.IEEERemainder(Math.Atan2(n2.Z, n2.X) - a1, 2 * Math.PI);
                int steps = Math.Max(1, (int)Math.Ceiling(Math.Abs(turn) / (Math.PI / 12)));   // every 15°
                for (int k = 0; k <= steps; k++)
                {
                    double a = a1 + turn * k / steps;
                    result.Add(cur + new P2(Math.Cos(a), Math.Sin(a)) * d);
                }
                continue;
            }
            var n = n1 + n2;
            double len = n.Length;
            // Miter (|n1 + n2| = 2 cos(half angle)), limited to 3× the offset so sharp corners don't spike.
            double scale = len < 1e-9 ? 0 : d * Math.Min(2 / (len * len), 3 / len);
            result.Add(cur + n * scale);
        }
        return result;
    }

    /// <summary>A flat shape: ellipses and polygons as one mesh, strips as quads per segment plus round joints.</summary>
    public static void AddShape(Node3D parent, Shape shape, float y, Material material, float grow = 0)
    {
        switch (shape)
        {
            case Ellipse e:
                parent.AddChild(Flat((e with { RadiusX = e.RadiusX + grow, RadiusZ = e.RadiusZ + grow }).Outline(48), y, material));
                break;
            case Polygon p:
                parent.AddChild(Flat(grow > 0 ? Grow(p.Points, grow) : p.Points, y, material));
                break;
            case Strip s:
                double half = s.Width / 2 + grow;
                for (int i = 0; i < s.Points.Count - 1; i++)
                {
                    var a = s.Points[i]; var b = s.Points[i + 1];
                    var d = b - a; double len = d.Length;
                    var n = new P2(-d.Z / len, d.X / len) * half;
                    parent.AddChild(Flat(new[] { a + n, b + n, b - n, a - n }, y, material));
                }
                foreach (var p in s.Points)
                    parent.AddChild(Flat(new Ellipse(p, half, half).Outline(24), y, material));
                break;
        }
    }

    /// <summary>Cone trees (one MultiMesh for foliage, one for trunks) at the given ground points.</summary>
    /// <summary>Trees at ground points (see <see cref="TreeFactory"/>).</summary>
    public static void AddTrees(Node3D parent, IReadOnlyList<Vector3> spots, ulong seed) => TreeFactory.AddForest(parent, spots, seed);

    /// <summary>A flagstick standing at <paramref name="at"/>, scaled up with <paramref name="scale"/> so far targets stay readable.</summary>
    public static Flagstick AddFlag(Node3D parent, Vector3 at, Color color, float scale = 1, bool growFlag = true)
    {
        var flag = new Flagstick(color, scale) { Position = at, GrowFlag = growFlag };
        parent.AddChild(flag);
        return flag;
    }
}
