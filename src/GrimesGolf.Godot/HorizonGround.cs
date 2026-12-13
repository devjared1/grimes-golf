using Godot;
using GrimesGolf.Core.Course;
using GrimesGolf.Core.Storage;

namespace GrimesGolf.Game;

/// <summary>
/// The land beyond the modeled ground, out to the horizon, from a course's <see cref="Horizon"/>: real hills and
/// valleys colored by what covers them (forest, pasture, water, towns). Scenery only; no ball gets here.
/// <para>
/// It's drawn as rings round the modeled ground, each with cells twice the size of the one inside it. Where two rings
/// meet, the finer one's odd edge points sit on the coarser one's edges, so there are no cracks. Right at the modeled
/// ground a collar starts from the ground's own edge points and eases from its heights to the surveyed land's over
/// <see cref="Blend"/> world units, so there's no step where one ends and the other begins.
/// </para>
/// </summary>
public static class HorizonGround
{
    /// <summary>How far past the modeled ground its edge heights ease into the surrounding land's (wu).</summary>
    public const double Blend = 50;

    /// <summary>How far the camera has to see for the furthest hills (wu).</summary>
    public const float ViewDistance = 14000;

    /// <summary>The far edge of the last, flat ring (wu from the middle of the course), past the end of the survey.</summary>
    private const double FlatEdge = 16000;

    /// <summary>Forest is drawn this much higher than its ground (wu): the canopy's top, so wooded hills keep their outline.</summary>
    private const double Canopy = 14;

    private const string Shader = """
        shader_type spatial;
        render_mode cull_disabled;
        uniform sampler2D cover : source_color, filter_linear_mipmap, repeat_disable;   // rgb color, a = how wooded
        uniform sampler2D crowns : filter_linear_mipmap, repeat_enable;
        uniform vec2 cover_origin;   // course coords (X north, Z east) of the texture's corner
        uniform vec2 cover_size;     // world units covered along X and Z
        uniform vec3 deep_a : source_color; uniform vec3 deep_b : source_color;
        uniform float treeline;      // world height where the trees give out, and where summer snow begins
        uniform float snowline;
        uniform float shade_side;    // 1 where slopes facing north are the shaded ones, -1 south of the equator
        uniform vec3 tundra : source_color; uniform vec3 rock : source_color;
        varying vec3 world_pos;
        varying vec3 world_normal;
        """ + Scenery.CloudGlsl + """
        void vertex() { world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; world_normal = (MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz; }
        float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
        float noise(vec2 p) {
            vec2 i = floor(p); vec2 f = fract(p); f = f * f * (3.0 - 2.0 * f);
            return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
        }
        void fragment() {
            vec2 p = world_pos.xz;
            vec2 course = vec2(-world_pos.z, world_pos.x);
            // The survey's cells are 30 wu squares: bend their edges so fields and woods don't end in stair-steps.
            vec2 bend = (vec2(noise(p * 0.021), noise(p * 0.021 + 37.0)) - 0.5) * 46.0 + (vec2(noise(p * 0.09), noise(p * 0.09 + 11.0)) - 0.5) * 12.0;
            vec2 q = course + bend;
            vec4 land = texture(cover, vec2((q.y - cover_origin.y) / cover_size.y, (q.x - cover_origin.x) / cover_size.x));
            // Broad light and dark patches (fields mown or grazed differently, stands of different trees).
            float broad = noise(p * 0.004) * 0.6 + noise(p * 0.017) * 0.4;
            vec3 c = land.rgb * mix(0.8, 1.2, broad);
            // Woods: tree crowns, lit on top and dark between, fading to an even tone with distance.
            // Further off the crowns blur together and whole stands show instead.
            float crown = texture(crowns, p / 46.0).r * 0.65 + texture(crowns, p / 17.0 + 0.37).r * 0.35;
            float stand = texture(crowns, p / 420.0 + 0.61).r;
            // High ground: the woods thin out to tundra round the treeline, steep ground there is bare rock, and round
            // the snowline it is snow, less of it the steeper the slope. Neither is a contour: both lines wander by a
            // couple of hundred units and sit lower on the shaded side of a mountain, and the snow begins as patches.
            // (Land that is nowhere near as high skips all of it, and is drawn as it always was.)
            float wood = land.a;
            float alpine = 0.0, snow = 0.0, rocky = 0.0;
            if (world_pos.y > treeline - 500.0) {
                vec3 up = normalize(world_normal);
                float steep = length(up.xz) / max(up.y, 0.05);
                float shaded = -up.z * shade_side;
                float ragged = (noise(p * 0.0013 + 21.0) - 0.5) * 240.0 + (noise(p * 0.006 + 5.0) - 0.5) * 110.0 + (noise(p * 0.031 + 9.0) - 0.5) * 36.0;
                alpine = smoothstep(-110.0, 110.0, world_pos.y + shaded * 150.0 - treeline + ragged);
                rocky = smoothstep(0.45, 0.9, steep);
                wood *= 1.0 - alpine;
                float patch = noise(p * 0.011 + 3.0) * 0.55 + noise(p * 0.047 + 7.0) * 0.45;
                float lying = (world_pos.y + shaded * 220.0 - snowline + ragged * 0.8) / 380.0 + 0.5 - smoothstep(0.6, 1.3, steep) * 0.45;
                snow = smoothstep(0.0, 0.18, lying - patch);
            }
            c *= mix(1.0, mix(0.55, 1.35, crown) * mix(0.7, 1.25, stand), wood);
            // (Only what the survey calls woods turns to tundra: it already knows the meadows, scree and lakes up there.)
            vec3 high = mix(tundra * mix(0.85, 1.15, broad), rock * mix(0.8, 1.2, noise(p * 0.023 + 13.0)), rocky);
            c = mix(c, high, alpine * max(land.a, rocky));
            c = mix(c, vec3(0.80, 0.84, 0.90), snow);
            // Next to the modeled ground it is the same deep rough, so the join doesn't show.
            float n = noise(p * 0.12) * 0.6 + noise(p * 0.6) * 0.4;
            c = mix(c, mix(deep_a, deep_b, n), COLOR.r);
            ALBEDO = c * cloud_light(world_pos, TIME, PROJECTION_MATRIX);
            ROUGHNESS = 1.0;
            SPECULAR = 0.1;
        }
        """;

    /// <summary>The color each kind of land is drawn (before the shader's shading), chosen to sit with the course's deep rough.</summary>
    /// <summary>(The colors are the region's: grass is green in Ohio and straw in Nevada.)</summary>
    private static Color ColorOf(LandCover c) => Scenery.ColorOf(Scenery.Look.Land(c));

    private static bool Wooded(LandCover c) => c is LandCover.Forest or LandCover.Evergreen or LandCover.Wetland;

    /// <summary>
    /// The surveyed land as a height function over course coordinates (the same datum as <paramref name="terrain"/>),
    /// with how wooded each point is.
    /// </summary>
    private sealed class Land
    {
        private readonly Horizon _horizon;
        private readonly Terrain _terrain;
        private readonly GeoFrame _frame;
        private readonly Ocean? _ocean;
        private readonly float[] _wooded;   // 0..1 per cover cell, softened
        private readonly Bounds _area;

        /// <summary>
        /// Where the trees give out and where summer snow begins here, as heights in the world (wu above the course's
        /// datum, like everything drawn): <see cref="Regions.TreelineFeet"/> and <see cref="Regions.SnowlineFeet"/>
        /// are above sea level, and so is the datum.
        /// </summary>
        public double Treeline { get; }
        public double Snowline { get; }

        public Land(Horizon horizon, Terrain terrain, GeoFrame frame, Ocean? ocean)
        {
            _horizon = horizon; _terrain = terrain; _frame = frame; _ocean = ocean;
            Treeline = Regions.TreelineFeet(frame.Lat0) * Units.FeetToWorld - terrain.Datum;
            Snowline = Regions.SnowlineFeet(frame.Lat0) * Units.FeetToWorld - terrain.Datum;
            _area = terrain.Area;
            var h = horizon.Heights;
            Covered = new Bounds(frame.Point(h.South, h.West), frame.Point(h.North, h.East));
            _wooded = Array.Empty<float>();
            if (horizon.Cover is { } cover)
            {
                var raw = new float[cover.Width * cover.Height];
                double dLat = (cover.North - cover.South) / cover.Height, dLon = (cover.East - cover.West) / cover.Width;
                for (int y = 0; y < cover.Height; y++)
                    for (int x = 0; x < cover.Width; x++)
                        raw[y * cover.Width + x] = Wooded(cover.At(cover.North - (y + 0.5) * dLat, cover.West + (x + 0.5) * dLon)) ? 1 : 0;
                // Softened over two cells either way, so the canopy's edge is a bank, not a wall of 30 wu steps.
                _wooded = new float[raw.Length];
                for (int y = 0; y < cover.Height; y++)
                    for (int x = 0; x < cover.Width; x++)
                    {
                        float sum = 0; int count = 0;
                        for (int dy = -2; dy <= 2; dy++)
                            for (int dx = -2; dx <= 2; dx++)
                            {
                                int yy = y + dy, xx = x + dx;
                                if (yy < 0 || yy >= cover.Height || xx < 0 || xx >= cover.Width) continue;
                                sum += raw[yy * cover.Width + xx]; count++;
                            }
                        _wooded[y * cover.Width + x] = sum / count;
                    }
            }
        }

        /// <summary>The area the survey covers (course coordinates).</summary>
        public Bounds Covered { get; }

        /// <summary>Distance outside the modeled ground (0 on it).</summary>
        public double Outside(P2 p) => new P2(Math.Max(Math.Max(_area.Min.X - p.X, p.X - _area.Max.X), 0), Math.Max(Math.Max(_area.Min.Z - p.Z, p.Z - _area.Max.Z), 0)).Length;

        /// <summary>How wooded a point is (0..1), blended between the cover cells around it.</summary>
        public double WoodedAt(P2 p)
        {
            if (_horizon.Cover is not { } c) return 0;
            double fx = Math.Clamp((_frame.Lon(p) - c.West) / (c.East - c.West) * c.Width - 0.5, 0, c.Width - 1.000001);
            double fy = Math.Clamp((c.North - _frame.Lat(p)) / (c.North - c.South) * c.Height - 0.5, 0, c.Height - 1.000001);
            int x = (int)fx, y = (int)fy;
            double tx = fx - x, ty = fy - y;
            double top = _wooded[y * c.Width + x] * (1 - tx) + _wooded[y * c.Width + x + 1] * tx;
            double bottom = _wooded[(y + 1) * c.Width + x] * (1 - tx) + _wooded[(y + 1) * c.Width + x + 1] * tx;
            return top * (1 - ty) + bottom * ty;
        }

        /// <summary>
        /// Height of the drawn land: the modeled ground's edge height at its edge, easing over <see cref="Blend"/> into
        /// the surveyed height, with the canopy on top of woods once clear of the course's own trees. Under the sea
        /// it's the bed, falling away from the shore for the <see cref="Ocean"/> to lie over.
        /// </summary>
        public double HeightAt(P2 p)
        {
            double d = Outside(p);
            double edge = _terrain.HeightAt(p);   // (flat beyond the modeled ground's edges)
            if (d <= 0) return edge;
            double surveyed = _horizon.Heights.At(_frame.Lat(p), _frame.Lon(p)) - _terrain.Datum;
            // (No canopy above the treeline: it thins out over the band where the shader thins the woods' color.)
            surveyed += Canopy * WoodedAt(p) * Smooth((d - 60) / 240) * (1 - Smooth((surveyed - (Treeline - 150)) / 300));
            if (_ocean != null) surveyed = _ocean.Bed(p, surveyed);
            return edge + (surveyed - edge) * Smooth(d / Blend);
        }
    }

    private static double Smooth(double t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }

    /// <summary>
    /// Adds the land around <paramref name="terrain"/> to <paramref name="parent"/>. False if the course has no
    /// horizon (or it doesn't reach past the modeled ground), when the caller draws its flat apron instead.
    /// </summary>
    public static bool Build(Node3D parent, Course course, Terrain terrain, Ocean.Dry? dry = null)
    {
        if (course.Horizon?.Value is not { } horizon || course.Frame is not { } frame) return false;
        var ocean = Ocean.Find(course, terrain);
        var land = new Land(horizon, terrain, frame, ocean);
        var area = terrain.Area;
        var covered = land.Covered;
        // Worth drawing only with a good margin of surveyed land on every side.
        if (covered.Min.X > area.Min.X - 500 || covered.Min.Z > area.Min.Z - 500 || covered.Max.X < area.Max.X + 500 || covered.Max.Z < area.Max.Z + 500) return false;

        var material = new ShaderMaterial { Shader = new Shader { Code = Shader } };
        material.SetShaderParameter("cover", CoverTexture(horizon, frame, covered, ocean));
        material.SetShaderParameter("crowns", new NoiseTexture2D
        {
            Width = 256, Height = 256, Seamless = true, GenerateMipmaps = true,
            Noise = new FastNoiseLite
            {
                NoiseType = FastNoiseLite.NoiseTypeEnum.Cellular, Frequency = 0.045f, FractalOctaves = 2,
                CellularDistanceFunction = FastNoiseLite.CellularDistanceFunctionEnum.Euclidean,
                CellularReturnType = FastNoiseLite.CellularReturnTypeEnum.Distance,
            },
        });
        material.SetShaderParameter("cover_origin", new Vector2((float)covered.Min.X, (float)covered.Min.Z));
        material.SetShaderParameter("cover_size", new Vector2((float)(covered.Max.X - covered.Min.X), (float)(covered.Max.Z - covered.Min.Z)));
        // (What the course's own ground is at its edge: deep rough, or the native ground where that isn't grass.)
        bool wild = Scenery.Look.Native != NativeGround.Grass;
        material.SetShaderParameter("deep_a", wild ? Scenery.ColorOf(Scenery.Look.NativeA) : Scenery.DeepRough);
        material.SetShaderParameter("deep_b", wild ? Scenery.ColorOf(Scenery.Look.NativeB) : Scenery.DeepRoughAlt);
        // Above the trees: the region's open grass gone thin and stony, and its bare ground grayer still.
        var open = Scenery.Look.Land(LandCover.Grass);
        var bare = Scenery.Look.Land(LandCover.Barren);
        material.SetShaderParameter("treeline", (float)land.Treeline);
        material.SetShaderParameter("snowline", (float)land.Snowline);
        material.SetShaderParameter("shade_side", frame.Lat0 < 0 ? -1f : 1f);
        material.SetShaderParameter("tundra", Scenery.ColorOf(open.Mix(bare, 0.4f)));
        material.SetShaderParameter("rock", Scenery.ColorOf(bare.Mix(new Rgb(0.33f, 0.33f, 0.34f), 0.6f)));

        void Add(ArrayMesh mesh) => parent.AddChild(new MeshInstance3D { Mesh = mesh, MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

        // Low draws the same land with cells twice the size.
        double cell = Graphics.Current == GraphicsQuality.Low ? 20 : 10;
        Add(Collar(terrain, land, Graphics.Current == GraphicsQuality.Low ? 4 : 2));

        // Rings: each reaches further and has cells twice as big; the last is flat, level with the survey's edge.
        // Every ring's outer edge lies on the next ring's grid (multiples of its cell, measured from the course's origin).
        static double Down(double v, double step) => Math.Floor(v / step) * step;
        static double Up(double v, double step) => Math.Ceiling(v / step) * step;
        var reaches = new[] { 600.0, 1800.0, double.MaxValue };
        // The first ring starts a little inside the modeled ground, and lies under it there.
        var inner = new Bounds(new P2(Up(area.Min.X + cell, cell), Up(area.Min.Z + cell, cell)), new P2(Down(area.Max.X - cell, cell), Down(area.Max.Z - cell, cell)));
        foreach (double reach in reaches)
        {
            double next = cell * 2;
            var outer = reach == double.MaxValue
                // To the survey's edge, and no further.
                ? new Bounds(new P2(Up(covered.Min.X, next), Up(covered.Min.Z, next)), new P2(Down(covered.Max.X, next), Down(covered.Max.Z, next)))
                : new Bounds(new P2(Math.Max(Down(area.Min.X - reach, next), Up(covered.Min.X, next)), Math.Max(Down(area.Min.Z - reach, next), Up(covered.Min.Z, next))),
                             new P2(Math.Min(Up(area.Max.X + reach, next), Down(covered.Max.X, next)), Math.Min(Up(area.Max.Z + reach, next), Down(covered.Max.Z, next))));
            foreach (var mesh in Ring(land, inner, outer, cell)) Add(mesh);
            inner = outer;
            cell = next;
        }
        Add(FlatRing(land, inner, cell));
        ocean?.Build(parent, dry);
        return true;
    }

    /// <summary>
    /// The drawn height of a ring's point: the land, sunk a little where it runs under the modeled ground and the
    /// collar so the two never fight over the same pixels.
    /// </summary>
    private static double RingHeight(Land land, P2 p)
    {
        double d = land.Outside(p);
        return land.HeightAt(p) - 4 * (1 - Smooth((d - 55) / 30));
    }

    /// <summary>
    /// One ring of land between two boxes as four grids (one per side, so the sides behind the camera are culled).
    /// The outer edge's odd points are put on the line between their even neighbors, where the next ring (cells twice
    /// as big) has its edge.
    /// </summary>
    private static IEnumerable<ArrayMesh> Ring(Land land, Bounds inner, Bounds outer, double cell)
    {
        double Height(P2 p)
        {
            {
                bool onX = Math.Abs(p.X - outer.Min.X) < 1e-6 || Math.Abs(p.X - outer.Max.X) < 1e-6;
                bool onZ = Math.Abs(p.Z - outer.Min.Z) < 1e-6 || Math.Abs(p.Z - outer.Max.Z) < 1e-6;
                static bool Odd(double v, double step) => ((long)Math.Round(v / step) & 1) == 1;
                if (onX && !onZ && Odd(p.Z, cell)) return (RingHeight(land, p - new P2(0, cell)) + RingHeight(land, p + new P2(0, cell))) / 2;
                if (onZ && !onX && Odd(p.X, cell)) return (RingHeight(land, p - new P2(cell, 0)) + RingHeight(land, p + new P2(cell, 0))) / 2;
            }
            return RingHeight(land, p);
        }

        // South and north sides run the full width; west and east fill in between them.
        var blocks = new[]
        {
            new Bounds(outer.Min, new P2(inner.Min.X, outer.Max.Z)),
            new Bounds(new P2(inner.Max.X, outer.Min.Z), outer.Max),
            new Bounds(new P2(inner.Min.X, outer.Min.Z), new P2(inner.Max.X, inner.Min.Z)),
            new Bounds(new P2(inner.Min.X, inner.Max.Z), new P2(inner.Max.X, outer.Max.Z)),
        };
        foreach (var b in blocks)
        {
            int ni = (int)Math.Round((b.Max.X - b.Min.X) / cell), nj = (int)Math.Round((b.Max.Z - b.Min.Z) / cell);
            if (ni <= 0 || nj <= 0) continue;
            var verts = new Vector3[(ni + 1) * (nj + 1)];
            var normals = new Vector3[verts.Length];
            var colors = new Color[verts.Length];
            for (int i = 0; i <= ni; i++)
                for (int j = 0; j <= nj; j++)
                {
                    var p = new P2(b.Min.X + i * cell, b.Min.Z + j * cell);
                    int k = i * (nj + 1) + j;
                    verts[k] = Scenery.ToGodot(p, (float)Height(p));
                    normals[k] = Normal(land, p, cell);
                    colors[k] = Near(land, p);
                }
            var indices = new int[ni * nj * 6];
            int n = 0;
            for (int i = 0; i < ni; i++)
                for (int j = 0; j < nj; j++)
                {
                    int k = i * (nj + 1) + j;
                    indices[n++] = k; indices[n++] = k + nj + 1; indices[n++] = k + 1;
                    indices[n++] = k + 1; indices[n++] = k + nj + 1; indices[n++] = k + nj + 2;
                }
            yield return Surface(verts, normals, colors, indices);
        }
    }

    /// <summary>
    /// Past the survey's edge: flat ground running on to the horizon, level with the edge at each point round it
    /// (<paramref name="step"/> apart, where the last ring's even edge points are).
    /// </summary>
    private static ArrayMesh FlatRing(Land land, Bounds box, double step)
    {
        var edge = new List<P2>();
        for (double z = box.Min.Z; z < box.Max.Z - 1e-6; z += step) edge.Add(new P2(box.Min.X, z));
        for (double x = box.Min.X; x < box.Max.X - 1e-6; x += step) edge.Add(new P2(x, box.Max.Z));
        for (double z = box.Max.Z; z > box.Min.Z + 1e-6; z -= step) edge.Add(new P2(box.Max.X, z));
        for (double x = box.Max.X; x > box.Min.X + 1e-6; x -= step) edge.Add(new P2(x, box.Min.Z));
        var center = box.Center;
        var verts = new Vector3[edge.Count * 2];
        var normals = new Vector3[verts.Length];
        var colors = new Color[verts.Length];
        for (int e = 0; e < edge.Count; e++)
        {
            float h = (float)RingHeight(land, edge[e]);
            var outward = edge[e] - center;
            outward *= FlatEdge / outward.Length;
            verts[2 * e] = Scenery.ToGodot(edge[e], h);
            verts[2 * e + 1] = Scenery.ToGodot(edge[e] + outward, h);
            normals[2 * e] = normals[2 * e + 1] = Vector3.Up;
            colors[2 * e] = colors[2 * e + 1] = new Color(0, 0, 0);
        }
        var indices = new List<int>(edge.Count * 6);
        for (int e = 0; e < edge.Count; e++)
        {
            int a = 2 * e, b = 2 * ((e + 1) % edge.Count);
            indices.AddRange(new[] { a, b, a + 1, b, b + 1, a + 1 });
        }
        return Surface(verts, normals, colors, indices.ToArray());
    }

    /// <summary>
    /// The join: from every <paramref name="step"/>th point round the modeled ground's edge, strips running outward,
    /// following the land (which starts at the ground's own edge heights) and ducking under the first ring at the end.
    /// </summary>
    private static ArrayMesh Collar(Terrain t, Land land, int step)
    {
        var edge = new List<(int I, int J)>();
        // (Every corner is kept whatever the step, so the collar's first row is exactly the ground's edge.)
        for (int j = 0; j < t.CountZ - 1; j += step) edge.Add((0, j));
        for (int i = 0; i < t.CountX - 1; i += step) edge.Add((i, t.CountZ - 1));
        for (int j = t.CountZ - 1; j > 0; j -= step) edge.Add((t.CountX - 1, j));
        for (int i = t.CountX - 1; i > 0; i -= step) edge.Add((i, 0));

        double[] rows = { 0, 4, 10, 18, 28, 40, 54, 70, 88, 108, 130 };
        var center = t.Area.Center;
        var verts = new Vector3[edge.Count * rows.Length];
        var normals = new Vector3[verts.Length];
        var colors = new Color[verts.Length];
        for (int e = 0; e < edge.Count; e++)
        {
            var start = t.Point(edge[e].I, edge[e].J);
            var outward = start - center;
            outward *= 1 / outward.Length;
            for (int r = 0; r < rows.Length; r++)
            {
                var p = start + outward * rows[r];
                double d = land.Outside(p);
                float h = r == 0 ? t.HeightAt(edge[e].I, edge[e].J) : (float)(land.HeightAt(p) - 3 * Smooth((d - 75) / 40));
                int k = e * rows.Length + r;
                verts[k] = Scenery.ToGodot(p, h);
                normals[k] = Normal(land, p, 4);
                colors[k] = Near(land, p);
            }
        }
        var indices = new List<int>(edge.Count * (rows.Length - 1) * 6);
        for (int e = 0; e < edge.Count; e++)
            for (int r = 0; r < rows.Length - 1; r++)
            {
                int a = e * rows.Length + r, b = ((e + 1) % edge.Count) * rows.Length + r;
                indices.AddRange(new[] { a, b, a + 1, b, b + 1, a + 1 });
            }
        return Surface(verts, normals, colors, indices.ToArray());
    }

    /// <summary>How much a point is drawn as the course's deep rough (red): all of it at the modeled ground, none 150 wu out.</summary>
    private static Color Near(Land land, P2 p) => new((float)(1 - Smooth((land.Outside(p) - 20) / 130)), 0, 0);

    private static Vector3 Normal(Land land, P2 p, double step)
    {
        // Height slope along course X and Z, then into Godot axes (x = course Z, z = -course X).
        double gx = (land.HeightAt(p + new P2(step, 0)) - land.HeightAt(p - new P2(step, 0))) / (2 * step);
        double gz = (land.HeightAt(p + new P2(0, step)) - land.HeightAt(p - new P2(0, step))) / (2 * step);
        return new Vector3((float)-gz, 1, (float)gx).Normalized();
    }

    private static ArrayMesh Surface(Vector3[] verts, Vector3[] normals, Color[] colors, int[] indices)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        arrays[(int)Mesh.ArrayType.Color] = colors;
        arrays[(int)Mesh.ArrayType.Index] = indices;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    /// <summary>
    /// The land's colors over <paramref name="covered"/> as a texture (rows along course X, columns along course Z,
    /// like the ground's coverage textures), with how wooded each texel is in alpha. Without a land cover file it's
    /// all pasture. The sea's bed is bare ground, so its shore is a beach and not a rim of the color water used to be.
    /// </summary>
    private static ImageTexture CoverTexture(Horizon horizon, GeoFrame frame, Bounds covered, Ocean? ocean)
    {
        int w = 16, h = 16;
        if (horizon.Cover is { } grid) { w = grid.Width; h = grid.Height; }
        var data = new byte[w * h * 4];
        for (int r = 0; r < h; r++)
            for (int c = 0; c < w; c++)
            {
                var p = new P2(covered.Min.X + (r + 0.5) / h * (covered.Max.X - covered.Min.X), covered.Min.Z + (c + 0.5) / w * (covered.Max.Z - covered.Min.Z));
                var kind = horizon.Cover?.At(frame.Lat(p), frame.Lon(p)) ?? LandCover.Pasture;
                if (ocean != null && ocean.Covers(p)) kind = LandCover.Barren;
                var color = ColorOf(kind).LinearToSrgb();
                int k = (r * w + c) * 4;
                data[k] = (byte)(color.R * 255 + 0.5f); data[k + 1] = (byte)(color.G * 255 + 0.5f); data[k + 2] = (byte)(color.B * 255 + 0.5f);
                data[k + 3] = (byte)(Wooded(kind) ? 255 : 0);
            }
        var image = Image.CreateFromData(w, h, false, Image.Format.Rgba8, data);
        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }
}
