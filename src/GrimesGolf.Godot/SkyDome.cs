using Godot;

namespace GrimesGolf.Game;

/// <summary>
/// The sky: a clear sky with a layer of cumulus that drifts with the wind, drawn by a sky shader (which also lights
/// the scene: ambient light and reflections come from the same picture).
/// <para>
/// The clouds are the ones that shade the ground. Both come from <see cref="Scenery.CloudGlsl"/>'s
/// <c>cloud_amount</c>: the ground asks whether there's cloud up the line to the sun, the sky draws cloud wherever
/// there is, so a shadow lies where its cloud is and moves with it. Here the layer has thickness: flat bases, tops
/// that rise where the noise is highest, and round puffs all over them (a 3D noise), after the cumulus in the
/// photograph this sky replaced. A ray crosses the layer in long steps and goes on in short ones wherever it meets
/// cloud; each bit of cloud is lit by how much cloud lies between it and the sun, and shown several times brighter
/// than the blue around it (in the view only: the sky's lighting of the course keeps the old levels).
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
        uniform float cloud_density = 0.018;                // how fast cloud hides what's behind it (per wu)
        uniform float cloud_lumps = 0.4;                    // how far the puffs push a cloud's skin in and out (in the noise's units)
        uniform float cloud_edge = 0.045;                   // how much of the noise it takes to go from clear air to full cloud
        uniform float cloud_gain = 3.2;                     // how much brighter clouds are in the view than in the lighting
        uniform float overcast = 0.0;                       // 1: a gray ceiling, lighter and darker in patches
        uniform float haze_reach = 9000.0;                  // clouds this far off (wu) are mostly lost in the haze
        uniform float energy = 1.0;
        uniform float sun_fill = 2.0;                       // the sun's glare in the sky's lighting (see clear_sky)
        uniform float steps = 10.0;
        uniform sampler3D billows : filter_linear, repeat_enable;
        """ + Scenery.CloudGlsl + """
        // (As cloud_amount, with the texture's smaller copies chosen by hand: far clouds would shimmer otherwise.)
        float amount(vec2 xz, float lod) {
            vec2 p = (xz - cloud_shadow.xy) / cloud_shadow.z;
            return textureLod(cloud_noise, p, lod).r + (textureLod(cloud_noise, p * 0.173 + vec2(0.37, 0.61), lod).r - 0.5) * 0.6;
        }
        float cloud_at(vec3 p, float lod, float small) {
            float h = p.y - cloud_cover.z;
            float a = clamp(h / cloud_thick, 0.0, 1.0);
            // How far past the level where cloud begins, with the noise's peaks pressed down: a cloud is a broad
            // heap, not a spire over each peak.
            float over = amount(p.xz, lod + 1.5) - cloud_cover.x;
            float heap = cloud_rise * 0.5, round_top = cloud_rise * 0.22;
            if (over > heap) over = heap + (over - heap) * round_top / (round_top + over - heap);
            // (By a power of the height: sides stand steep and tops come out rounded. The base is tucked in a little.)
            float body = over - pow(a, 2.0) * cloud_rise - (1.0 - smoothstep(0.0, 0.1, a)) * 0.03;
            if (body < -cloud_lumps * 0.5) return -1.0;   // (nowhere near a cloud)
            if (body < -cloud_lumps * 0.21) return 0.0;   // (near one, but further out than a puff reaches)
            // The lumps: round puffs that swell the cloud's skin out and leave creases between them, bigger ones
            // with smaller ones on them (the small ones only where the steps are short enough to draw them). They
            // drift a little faster than the clouds they're on, so the clouds change as they go.
            vec3 q = vec3(p.x - cloud_shadow.x * 1.2, h, p.z - cloud_shadow.y * 1.2);
            float far = mix(texture(billows, q / 900.0).r, texture(billows, q / 330.0 + 0.3).r, 0.3 * small);
            // (By the square of the distance from a puff's middle: a round crown there, not a point.)
            body += (0.14 - far * far) * 1.5 * cloud_lumps * (0.55 + 0.45 * a);
            return clamp(body / cloud_edge, 0.0, 1.0);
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
                float span = cloud_thick * along;
                int n = AT_CUBEMAP_PASS ? 4 : int(steps);
                if (!AT_CUBEMAP_PASS) n *= 2;
                float dt = span / float(n);
                // The layer is crossed in long steps until one lands in or near cloud; then the ray goes back a step and
                // on in short ones, since a cloud's look is all in its first few dozen wu. (Long steps alone
                // would turn the lumps and the edges into stripes.) Short steps are longer far off, where a
                // pixel covers more; the lighting takes the long ones only.
                float fine = max(10.0, t0 * 0.005);
                int close_left = AT_CUBEMAP_PASS ? 0 : int(steps) * 4;
                bool close = false;
                int clear = 0;
                // Each pixel starts its steps at its own depth, which hides them.
                float own = fract(52.9829189 * fract(dot(FRAGCOORD.xy, vec2(0.06711056, 0.00583715))));
                float jitter = AT_CUBEMAP_PASS ? 0.5 : own;
                float lod = max(0.0, log2(t0 / 3500.0));
                if (AT_CUBEMAP_PASS) lod = max(lod, log2(dt / 90.0));
                float small = AT_CUBEMAP_PASS ? 0.0 : 1.0 - smoothstep(30.0, 70.0, fine);
                float through = 1.0;
                vec3 sum = vec3(0.0);
                // To the eye a sunlit cloud is far brighter than the blue beside it. In the sky's lighting it stays
                // as it was, or the brighter clouds would light the whole course up with them.
                float gain = AT_CUBEMAP_PASS ? 1.0 : mix(cloud_gain, 1.0, overcast);
                float first = amount(POSITION.xz + d.xz * t0, lod);
                float t = t0 + dt * jitter;
                for (int i = 0; i < 200; i++) {
                    if (t >= t0 + span || through < 0.02) break;
                    float a = (t - t0) / span;
                    vec2 over = POSITION.xz + d.xz * t;
                    vec3 p = vec3(over.x, cloud_cover.z + cloud_thick * a, over.y);
                    float dens = cloud_at(p, lod, small);
                    if (dens >= 0.0 && !close && close_left > 0 && fine < dt) {
                        close = true;
                        clear = 0;
                        t = max(t - dt, t0) + fine * jitter;
                        continue;
                    }
                    if (dens > 0.002) {
                        // How much cloud lies between here and the sun: the sunward sides are bright, the rest in shade.
                        float toward = max(cloud_at(p + sun_dir * cloud_thick * 0.14, lod + 0.5, small), 0.0)
                                     + cloud_at(p + sun_dir * cloud_thick * 0.5, lod + 1.5, 0.0) * 0.8;
                        toward = max(toward, 0.0);
                        // (The bases are in the cloud's own shade whichever side the sun is on.)
                        float lit = exp(-toward * 2.0) * (0.5 + 0.5 * smoothstep(0.0, 0.45, a));
                        float hide = 1.0 - exp(-dens * cloud_density * (close ? fine : dt));
                        sum += through * hide * mix(cloud_dark, cloud_lit * gain, lit);
                        through *= 1.0 - hide;
                        clear = 0;
                    } else clear++;
                    if (close) {
                        close_left--;
                        // (Out the far side of a cloud: long steps again, to the next one.)
                        if (close_left <= 0 || float(clear) * fine > dt + fine) close = false;
                    }
                    t += close ? fine : dt;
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
            _material.SetShaderParameter("billows", new NoiseTexture3D
            {
                Width = 64, Height = 64, Depth = 64, Seamless = true,
                Noise = new FastNoiseLite
                {
                    NoiseType = FastNoiseLite.NoiseTypeEnum.Cellular, Frequency = 0.055f, FractalType = FastNoiseLite.FractalTypeEnum.None,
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

    /// <summary>
    /// Steps per pixel on a preset: twice this many long ones across the layer, and up to twice this many short ones
    /// inside the clouds. More is smoother and costs more.
    /// </summary>
    public static float Steps(Core.Storage.GraphicsQuality q) => q switch
    {
        Core.Storage.GraphicsQuality.Ultra => 20,
        Core.Storage.GraphicsQuality.High => 14,
        _ => 8,
    };
}
