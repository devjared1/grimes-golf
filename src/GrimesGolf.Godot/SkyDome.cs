using Godot;

namespace GrimesGolf.Game;

/// <summary>
/// The sky: a clear sky with a layer of cumulus that drifts with the wind, drawn by a sky shader (which also lights
/// the scene: ambient light and reflections come from the same picture).
/// <para>
/// The clouds are the ones that shade the ground. Both come from <see cref="Scenery.CloudGlsl"/>'s
/// <c>cloud_amount</c>: the ground asks whether there's cloud up the line to the sun, the sky draws cloud wherever
/// there is, so a shadow lies where its cloud is and moves with it. Here the layer has thickness (flat bases, tops
/// that rise where the noise is highest, billowed by a finer noise), walked through in a few steps and lit from the
/// sun's side.
/// </para>
/// <para>
/// The sun doesn't move (no time of day). On the Low preset and the iPad the sky is the photograph it always was
/// (<see cref="Scenery.SkyPanorama"/>): its clouds stand still, and the ground's shade drifts on its own as before.
/// </para>
/// </summary>
public static class SkyDome
{
    private const string Shader = """
        shader_type sky;
        uniform vec3 sun_dir = vec3(0.0, 0.74, 0.67);      // towards the sun
        uniform vec3 zenith = vec3(0.10, 0.22, 0.55);
        uniform vec3 horizon = vec3(0.55, 0.68, 0.85);
        uniform vec3 ground = vec3(0.17, 0.22, 0.12);
        uniform vec3 sun_glow = vec3(1.0, 0.92, 0.8);
        uniform vec3 cloud_lit = vec3(1.6, 1.55, 1.5);
        uniform vec3 cloud_dark = vec3(0.38, 0.42, 0.5);
        uniform float cloud_thick = 450.0;                  // from the clouds' flat bases to their highest tops (wu)
        uniform float cloud_rise = 0.22;                    // how much more of the noise a cloud needs to reach its top
        uniform float cloud_density = 0.012;                // how fast cloud hides what's behind it (per wu)
        uniform float overcast = 0.0;                       // 1: a gray ceiling, lighter and darker in patches
        uniform float haze_reach = 9000.0;                  // clouds this far off (wu) are mostly lost in the haze
        uniform float energy = 1.0;
        uniform float sun_fill = 2.0;                       // the sun's glare in the sky's lighting (see clear_sky)
        uniform float steps = 10.0;
        uniform sampler2D billows : filter_linear_mipmap, repeat_enable;
        """ + Scenery.CloudGlsl + """
        // (As cloud_amount, with the texture's smaller copies chosen by hand: far clouds would shimmer otherwise.)
        float amount(vec2 xz, float lod) {
            vec2 p = (xz - cloud_shadow.xy) / cloud_shadow.z;
            return textureLod(cloud_noise, p, lod).r + (textureLod(cloud_noise, p * 0.173 + vec2(0.37, 0.61), lod).r - 0.5) * 0.6;
        }
        float cloud_at(vec3 p, float lod) {
            float a = clamp((p.y - cloud_cover.z) / cloud_thick, 0.0, 1.0);
            // The billows drift a little faster than the clouds they're on, so the clouds change as they go.
            vec2 q = p.xz - cloud_shadow.xy * 1.2;
            float b = textureLod(billows, q / 1500.0, lod).r * 0.75 + textureLod(billows, q / 470.0 + 0.3, lod).r * 0.25;
            float shape = amount(p.xz, lod) + (b - 0.5) * 0.15 * (0.4 + 0.6 * a);
            // (By the square of the height: tops come out rounded, not as spires over each peak of the noise.)
            float need = cloud_cover.x + pow(a, 1.6) * cloud_rise + (1.0 - smoothstep(0.0, 0.1, a)) * 0.03;
            return clamp((shape - need) / 0.11, 0.0, 1.0);
        }
        vec3 clear_sky(vec3 d) {
            float up = clamp(d.y, 0.0, 1.0);
            vec3 c = mix(horizon, zenith, pow(up, 0.45));
            float s = max(dot(d, sun_dir), 0.0);
            c += sun_glow * (pow(s, 8.0) * 0.16 + pow(s, 180.0) * 0.7);
            // The sun itself, only in the view: in the lighting it would be a second sun on top of the scene's own.
            if (!AT_CUBEMAP_PASS) c += sun_glow * smoothstep(0.99986, 0.99996, s) * 30.0;
            // In the lighting, the sun's glare spread wide instead: the light that reaches into the shade from its side
            // of the sky (the photograph this sky replaced lit the scene with its sun the same way).
            else c += sun_glow * pow(s, 3.0) * sun_fill;
            return mix(c, ground, smoothstep(0.0, -0.06, d.y));
        }
        void sky() {
            vec3 d = normalize(EYEDIR);
            vec3 col = clear_sky(d);
            if (d.y > 0.003) {
                // (Bent down a little towards the horizon, as the Earth bends the real layer away.)
                float along = 1.0 / (d.y + 0.05);
                float t0 = max(cloud_cover.z - POSITION.y, 10.0) * along;
                int n = AT_CUBEMAP_PASS ? 4 : int(steps);
                float dt = cloud_thick * along / float(n);
                // Each pixel starts its steps at its own depth, which hides the steps where they're short (overhead);
                // low in the sky they're long, and the same trick would only make noise.
                float own = fract(52.9829189 * fract(dot(FRAGCOORD.xy, vec2(0.06711056, 0.00583715))));
                float jitter = AT_CUBEMAP_PASS ? 0.5 : own;
                float lod = max(0.0, max(log2(t0 / 3500.0), log2(dt / 90.0)));
                float through = 1.0;
                vec3 sum = vec3(0.0);
                float first = amount(POSITION.xz + d.xz * t0, lod);
                for (int i = 0; i < n; i++) {
                    float a = (float(i) + jitter) / float(n);
                    vec2 over = POSITION.xz + d.xz * (t0 + dt * (float(i) + jitter));
                    vec3 p = vec3(over.x, cloud_cover.z + cloud_thick * a, over.y);
                    float dens = cloud_at(p, lod);
                    if (dens > 0.002) {
                        // How much cloud lies between here and the sun: the sunward sides are bright, the rest in shade.
                        float toward = cloud_at(p + sun_dir * cloud_thick * 0.32, lod + 1.0)
                                     + cloud_at(p + sun_dir * cloud_thick * 0.75, lod + 1.5) * 0.6;
                        float lit = exp(-toward * 2.4) * (0.3 + 0.7 * a);
                        float hide = 1.0 - exp(-dens * cloud_density * dt);
                        sum += through * hide * mix(cloud_dark, cloud_lit, lit);
                        through *= 1.0 - hide;
                        if (through < 0.02) break;
                    }
                }
                float alpha = 1.0 - through;
                if (alpha > 0.001) {
                    vec3 c = sum / alpha;
                    c *= mix(1.0, 0.72 + 0.56 * first, overcast);
                    // Thin cloud between the eye and the sun glows (the silver lining).
                    float s = max(dot(d, sun_dir), 0.0);
                    c += sun_glow * pow(s, 20.0) * through * 2.5;
                    float far = 1.0 - exp(-t0 / haze_reach);
                    c = mix(c, horizon * mix(1.0, 0.9, overcast), far * 0.92);
                    col = mix(col, c, alpha * (1.0 - far * far * mix(0.6, 0.0, overcast)));
                }
            }
            COLOR = col * energy;
        }
        """;

    private static ShaderMaterial? _material;

    /// <summary>The sky's material: made once, its uniforms set by <see cref="WeatherLook"/>.</summary>
    public static ShaderMaterial Material
    {
        get
        {
            if (_material != null) return _material;
            _material = new ShaderMaterial { Shader = new Shader { Code = Shader } };
            // Cauliflower lumps for the clouds' edges and tops.
            _material.SetShaderParameter("billows", new NoiseTexture2D
            {
                Width = 512, Height = 512, Seamless = true, GenerateMipmaps = true,
                Noise = new FastNoiseLite
                {
                    NoiseType = FastNoiseLite.NoiseTypeEnum.Cellular, Frequency = 0.012f, FractalOctaves = 4, FractalGain = 0.55f,
                    CellularDistanceFunction = FastNoiseLite.CellularDistanceFunctionEnum.Euclidean,
                    CellularReturnType = FastNoiseLite.CellularReturnTypeEnum.Distance, Seed = 7,
                },
            });
            _material.SetShaderParameter("sun_dir", -Scenery.SunShines);
            return _material;
        }
    }

    /// <summary>Whether a preset draws this sky (otherwise the photograph).</summary>
    public static bool UsedOn(Core.Storage.GraphicsQuality q)
    {
#if GG_IOS
        return false;
#else
        return q != Core.Storage.GraphicsQuality.Low;
#endif
    }

    /// <summary>Steps through the cloud layer per pixel on a preset: more is smoother and costs more.</summary>
    public static float Steps(Core.Storage.GraphicsQuality q) => q switch
    {
        Core.Storage.GraphicsQuality.Ultra => 20,
        Core.Storage.GraphicsQuality.High => 14,
        _ => 8,
    };
}
