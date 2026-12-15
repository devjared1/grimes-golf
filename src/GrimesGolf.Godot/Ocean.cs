using Godot;
using GrimesGolf.Core.Course;
using GrimesGolf.Core.Storage;

namespace GrimesGolf.Game;

/// <summary>
/// The sea (or a great lake) beside a course, from the <see cref="Sea"/> found in its horizon: one level sheet of
/// water over the open-water cells and on past the survey's edge to the horizon, with swell, the sky in it, and surf
/// where it meets the shore. It is drawn where the course plays the sea (<see cref="SeaSheet"/>, <see cref="Hole.Sea"/>),
/// and not over the course's built surfaces, which play as themselves (<see cref="Dry"/>). <see cref="HorizonGround"/>
/// draws the land it lies against and asks this where the sea's bed is (<see cref="Bed"/>).
/// <para>
/// The sheet is flat: the waves are all in how it is lit. Swell is a few trains of waves worked out per pixel, running
/// with the wind out at sea and turning to roll in square to the shore near it, with a small scrolling ripple map
/// on top; each fades out as it gets too small on screen to draw, so far water is calm and doesn't shimmer. The
/// shore comes from a texture of the sea's own grid (distance from the shore, and how open the water is): the
/// breakers are lines of that distance moving in, so they follow the coast, and they only form on open water, not up
/// a creek. Close by, where the modeled ground's real beach is under the sheet, the depth of water in front of the
/// ground gives the true waterline its wash and lets the sand show through the shallows (not on Low, where the
/// sheet is opaque and costs no more than the land it replaces).
/// </para>
/// </summary>
public sealed class Ocean
{
    /// <summary>
    /// How far above the sea's surveyed height the sheet lies (wu). Surveys flatten the sea to exactly its level, and
    /// the modeled ground keeps that height where it reaches over the water: the sheet has to clear it.
    /// </summary>
    public const double Lift = SeaSheet.Lift;

    /// <summary>How far inland of the mapped shore the sheet is still drawn (wu), for low ground the survey and the land cover disagree about.</summary>
    private const float LandReach = (float)SeaSheet.LandReach;

    /// <summary>How far past the survey's edge the sheet runs (wu), as far as the land's flat ring does.</summary>
    private const double Reach = 16000;

    /// <summary>The sheet is made of squares this many cover cells across, left out where there's no sea under them.</summary>
    private const int Tile = 8;

    /// <summary>The water's own color far out, and over the shoals by the shore.</summary>
    private static readonly Color Deep = new(0.012f, 0.065f, 0.11f), Shoal = new(0.07f, 0.24f, 0.25f);

    private const string Shader = """
        shader_type spatial;
        // (The sky's light on water is its reflection, which this shader makes itself, as the ponds' does.)
        #ifdef SEE_BED
        render_mode blend_mix, cull_disabled, depth_draw_always, ambient_light_disabled;
        uniform sampler2D depth_tex : hint_depth_texture, filter_nearest;
        #else
        render_mode cull_disabled, ambient_light_disabled;
        #endif
        uniform sampler2D sea_map : filter_linear, repeat_disable;   // r: distance from the shore (wu, + at sea), g: how open the water is
        uniform vec4 sea_box;                                         // world x and z of the map's north-west corner, its size along x and z
        uniform sampler2D ripples : filter_linear_mipmap, repeat_enable;   // a normal map of small waves
        uniform vec3 deep_color : source_color;
        uniform vec3 shoal_color : source_color;
        uniform float land_reach;
        uniform float land_fade;
        #ifdef HAS_LINE
        // Near the course, the shore where a surveyed line puts it (Sea.Line, ShoreField): r the distance from it (wu,
        // + at sea), g how much the line decides it. A texel per grid point, columns along x (east), rows along -z.
        uniform sampler2D line_map : filter_linear, repeat_disable;
        uniform vec3 line_box;     // course X and Z (north, east) of the grid's first point, and its spacing (wu)
        uniform vec2 line_size;    // its points along Z and along X
        uniform float line_reach;
        uniform float line_fade;
        #endif
        // The water's depth where the bed was lowered (Sea.Bed): at the shore, where that step starts and ends
        // (wu from the shore), then how much more for each wu out, as far as the shelf goes.
        uniform vec4 bed;
        uniform float shelf_width;
        uniform float lift;
        #ifdef KEEP_DRY
        // The course's built surfaces, which play as themselves and so are never under the sea (SeaSheet, Hole.LieAt),
        // in red, over the modeled ground.
        uniform sampler2D dry_mask : filter_linear, repeat_disable;
        uniform vec2 dry_origin;   // course coords (X north, Z east) of the texture's corner
        uniform vec2 dry_size;     // world units covered along X and Z
        #endif
        varying vec3 world_pos;
        """ + Scenery.CloudGlsl + Scenery.ShadeGlsl + Scenery.WaterGlsl + """
        void vertex() {
            world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
            TANGENT = vec3(1.0, 0.0, 0.0);
            BINORMAL = vec3(0.0, 0.0, 1.0);
        }
        // The distance from the shore at a world point (x, z), and how much a surveyed line decides it: the line's grid
        // where it reaches, the cover's map everywhere else.
        vec2 shore_at(vec2 p) {
            #ifdef HAS_LINE
            vec2 cell = (vec2(p.x - line_box.y, -p.y - line_box.x) / line_box.z + 0.5) / line_size;
            vec2 inner = 0.5 / line_size;
            if (all(greaterThanEqual(cell, inner)) && all(lessThanEqual(cell, 1.0 - inner))) return textureLod(line_map, cell, 0.0).rg;
            #endif
            return vec2(textureLod(sea_map, (p - sea_box.xy) / sea_box.zw, 0.0).r, 0.0);
        }
        // The slope of one train of waves (length and height in wu) running along dir, gone once a wave is a few pixels long.
        vec2 train(vec2 p, vec2 dir, float len, float high, float t, float px) {
            float k = 6.2832 / len;
            return dir * (high * k * cos(dot(p, dir) * k - sqrt(9.8 * k) * t) * (1.0 - smoothstep(0.12, 0.4, px / len)));
        }
        // What the sea mirrors along a direction: the sky's colors and, softly, the clouds that are really up there.
        vec3 sea_mirror(vec3 world, vec3 r) {
            float up = clamp(r.y, 0.0, 1.0);
            vec3 c = mix(sky_horizon.rgb, sky_zenith.rgb, pow(up, 0.45));
            vec2 over = world.xz + r.xz * (cloud_cover.z / (up + 0.05));
            float cloud = smoothstep(cloud_cover.x - 0.1, cloud_cover.x + 0.35, cloud_amount(over));
            return mix(c, mix(sky_cloud.rgb, sky_horizon.rgb, 0.35 + 0.5 * (1.0 - smoothstep(0.05, 0.4, up))), cloud * mix(0.6, 1.0, sky_cloud.a));
        }
        void fragment() {
            vec2 p = world_pos.xz;
            vec2 uv = (p - sea_box.xy) / sea_box.zw;
            vec2 map = textureLod(sea_map, uv, 0.0).rg;
            vec2 here = shore_at(p);
            float shore = here.x;
            // (How far inland the sheet still reaches, and fades in over: a few wu from a surveyed line, more from the cover's.)
            float reach = land_reach, fade = land_fade;
            #ifdef HAS_LINE
            reach = mix(land_reach, line_reach, here.y);
            fade = mix(land_fade, line_fade, here.y);
            #endif
            if (shore < -reach) discard;
            #ifdef KEEP_DRY
            vec2 dry_uv = vec2((p.x - dry_origin.y) / dry_size.y, (-p.y - dry_origin.x) / dry_size.x);
            if (all(greaterThanEqual(dry_uv, vec2(0.0))) && all(lessThanEqual(dry_uv, vec2(1.0)))) {
                if (textureLod(dry_mask, dry_uv, 0.0).r > 0.5) discard;
            }
            #endif
            // Which way is out to sea, from how the distance changes a little way along x and z.
            const float e = 20.0;
            vec2 seaward = vec2(shore_at(p + vec2(e, 0.0)).x, shore_at(p + vec2(0.0, e)).x) - shore;
            seaward /= max(length(seaward), 0.2 * e);
            // Open water has swell and surf; a river, a creek or a harbor is nearly still.
            float open = smoothstep(0.26, 0.42, map.g);
            float blow = clamp(scenery_wind.z / 12.0, 0.35, 1.6);
            float px = length(fwidth(p));
            float t = TIME;

            // Out at sea the swell runs with the wind, in three trains a little apart in heading.
            vec2 wind = normalize(scenery_wind.xy + vec2(0.0001, 0.0));
            vec2 side = vec2(-wind.y, wind.x);
            float near = 1.0 - smoothstep(40.0, 170.0, shore);
            float sea_state = (0.35 + 0.65 * open) * (0.6 + 0.4 * blow);
            vec2 slope = (train(p, wind, 67.0, 0.45, t, px)
                        + train(p, normalize(wind + side * 0.45), 37.0, 0.3, t, px)
                        + train(p, normalize(wind - side * 0.7), 19.0, 0.16, t, px)) * sea_state * (1.0 - 0.75 * near);
            // By the shore it has turned to come in square to the beach: lines of the distance from the shore, moving
            // in, each a little ahead or behind along its length so no line is ruled.
            float wander = (texture(cloud_noise, p / 310.0).r - 0.5) * 1.3;
            float roll = shore / 29.0 + t * 0.12 + wander;
            float steep = 0.4 + 2.0 * (1.0 - smoothstep(5.0, 80.0, shore));
            slope += seaward * (-0.4 * (6.2832 / 29.0) * sin(roll * 6.2832)) * near * open * steep * (1.0 - smoothstep(0.12, 0.4, px / 29.0));
            // Small waves on top of it all, blown along: two copies of a ripple map sliding over each other.
            vec2 drift = wind * t;
            vec2 small = (texture(ripples, p / 13.0 - drift * 0.055).xy - 0.5) * 0.9 + (texture(ripples, p.yx / 47.0 + drift.yx * 0.021 + 0.37).yx - 0.5) * 1.3;
            slope += small * 0.36 * blow * (0.5 + 0.5 * open);

            // How deep the water is here: where the bed was lowered it's known; over the modeled ground it's measured.
            float depth = bed.x * smoothstep(bed.y, bed.z, shore) + clamp(shore, 0.0, shelf_width) * bed.w;
            #ifdef SEE_BED
            float away = length(VERTEX);
            if (away < 1500.0) {
                vec4 under = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, texture(depth_tex, SCREEN_UV).r, 1.0);
                under.xyz /= under.w;
                vec3 ray = normalize(VERTEX);
                float along = (VERTEX.z - under.z) / max(-ray.z, 0.05);
                float seen = max(along, 0.0) * abs(dot(ray, normalize((VIEW_MATRIX * vec4(0.0, 1.0, 0.0, 0.0)).xyz)));
                // (The modeled ground's sea is a flat floor just under the sheet, not a bed: once the water is
                // nearly that deep it's the sea proper, as deep as the shelf says.)
                // Where a surveyed line says where the shore is, well out from it is the sea proper however near the
                // sheet the floor is: surveys flatten the sea at a tide or two, and a floor a few cm under the sheet
                // out there isn't a shoal.
                float offshore = 0.0;
                #ifdef HAS_LINE
                offshore = smoothstep(8.0, 25.0, shore);
                #endif
                // (No deeper than that, though: past the modeled ground the bed the land around draws is already the
                // shelf's (Sea.Bed), and adding the two made the water a shade deeper there than over the modeled
                // ground's floor, along its straight edge.)
                seen = mix(seen, max(seen, depth), max(smoothstep(0.45 * lift, 0.9 * lift, seen), offshore));
                depth = mix(seen, depth, smoothstep(700.0, 1500.0, away));
            }
            #endif

            // Surf. Each line that rolls in breaks as it nears the beach and leaves white water behind it (to
            // seaward), torn into patches; and the last of it washes up and back along the waterline.
            // (The foam's holes: the clouds' noise read small, at two sizes sliding past each other, 0..1.)
            // (Seen from far or high up, a pixel spans many of the lace's holes: the noise's small mip levels are a few
            // texels repeated every couple of wu, which the foam's sharp cut below turns into squares. There the lace is
            // its mean, and the cut is softened as far as the pixel's size calls for, so the foam is how much of it there is.)
            float coarse = smoothstep(0.08, 0.45, px);
            float lace = clamp((texture(cloud_noise, p / 1.9 - drift * 0.03).r * 0.55 + texture(cloud_noise, p.yx / 0.83 + drift.yx * 0.05).r * 0.45 - 0.33) / 0.34, 0.0, 1.0);
            lace = mix(lace, 0.5, coarse);
            float patches = clamp((texture(cloud_noise, p / 11.0 + drift * 0.004).r - 0.3) / 0.4, 0.0, 1.0);
            patches = mix(patches, 0.5, smoothstep(1.5, 5.0, px));
            float phase = fract(roll);
            float breaking = (1.0 - smoothstep(20.0, 75.0, shore)) * smoothstep(-6.0, 3.0, shore);
            // (Thick just behind the crest, thinning to nothing a third of the way back to the next.)
            float behind = max(exp(-phase * 7.0), smoothstep(0.975, 1.0, phase));
            float much = behind * breaking * (0.55 + 0.6 * patches);
            float wash = 0.5 + 0.5 * sin(t * 0.7 + wander * 4.0);
            much = max(much, (1.0 - smoothstep(0.0, 0.12 + 0.2 * wash, depth)) * 0.9);
            // (Whitecaps far out, in a blow.)
            much = max(much, patches * 0.45 * smoothstep(12.0, 22.0, scenery_wind.z) * (1.0 - smoothstep(0.3, 1.2, px)));
            float foam = smoothstep(1.0 - much - 0.35 * coarse, 1.2 - much + 0.35 * coarse, lace * 0.75 + patches * 0.25) * open;

            NORMAL_MAP = normalize(vec3(-slope, 1.0)) * 0.5 + 0.5;
            vec3 n = normalize(vec3(-slope.x, 1.0, -slope.y));
            vec3 eye = normalize(CAMERA_POSITION_WORLD - world_pos);
            // Far off, waves too small to draw still face the eye more than a flat sheet would: the sea near the
            // horizon is darker than the sky over it, not a mirror of it.
            float fresnel = min(0.02 + 0.98 * pow(1.0 - clamp(dot(n, eye), 0.0, 1.0), 5.0), 0.62);
            vec3 mirrored = reflect(-eye, n);
            mirrored.y = abs(mirrored.y) + 0.07;
            float light = cloud_light(world_pos, TIME, PROJECTION_MATRIX);
            vec3 mirror = sea_mirror(world_pos, normalize(mirrored)) * light;

            // Green over the shoals, dark blue off the shelf, the bed showing through the last of it.
            float murk = 1.0 - exp(-depth * 2.5);
            vec3 body = mix(shoal_color, deep_color, min(smoothstep(0.3, 2.5, depth), smoothstep(0.0, 110.0, shore))) * light;
            body = mix(body, vec3(0.86, 0.88, 0.86), foam * 0.85);
            ALBEDO = body;
            EMISSION = body * sky_horizon.rgb * 0.45 * (1.0 - fresnel) + mirror * fresnel * (1.0 - foam * 0.8);
            // (The sun's glitter: sharp close by, spread and fainter over water too far off to show its ripples.)
            float blurred = smoothstep(0.05, 0.6, px);
            ROUGHNESS = mix(0.09, 0.5, max(foam, blurred));
            SPECULAR = mix(0.5, 0.2, blurred);
            #ifdef SEE_BED
            float alpha = clamp(mix(0.3, 1.0, murk) + foam * 0.5, 0.0, 1.0);
            ALPHA = mix(alpha, 1.0, fresnel) * smoothstep(0.0, 0.04, depth) * smoothstep(-reach, fade - reach, shore);
            #endif
        }
        """;

    private readonly Sea _sea;
    private readonly GeoFrame _frame;
    private readonly double _datum, _surface, _step;

    private Ocean(Sea sea, GeoFrame frame, double datum, double surface, double step)
    {
        _sea = sea; _frame = frame; _datum = datum; _surface = surface; _step = step;
    }

    /// <summary>
    /// The sea beside a course, or null if it has none (most don't): the <see cref="SeaSheet"/> it plays
    /// (<see cref="Hole.Sea"/>, found when it loaded, with its surface at the height the sea has in the modeled
    /// ground), so the sheet is drawn exactly where play has the water and a ball is in the sea where the player sees
    /// it go in.
    /// </summary>
    public static Ocean? Find(Course course, Terrain terrain) =>
        course.Holes.Count > 0 && course.Holes[0].Sea is { } sheet && course.Frame is { } frame
            ? new Ocean(sheet.Sea, frame, terrain.Datum, sheet.Surface, sheet.Step) : null;

    /// <summary>
    /// The height the land around is drawn at a course point where the survey has <paramref name="surveyed"/> (both
    /// in the course's frame): the same on land, the sea's bed on the water (see <see cref="Sea.Bed"/>).
    /// </summary>
    public double Bed(P2 p, double surveyed) => _sea.Bed(_frame.Lat(p), _frame.Lon(p), surveyed + _datum, _step) - _datum;

    /// <summary>Whether a course point is on the sea.</summary>
    public bool Covers(P2 p) => _sea.At(_frame.Lat(p), _frame.Lon(p));

    /// <summary>
    /// The course's built surfaces that play as themselves under the sea's level (<c>TerrainGround.DryMask</c>), in red
    /// over <paramref name="Area"/>: the sheet isn't drawn there, as play doesn't count the sea there (<see cref="Hole.LieAt"/>).
    /// Nor over the mapped ponds that lie level, which have their own water.
    /// </summary>
    public readonly record struct Dry(Texture2D Mask, Bounds Area);

    /// <summary>Adds the sea's surface to <paramref name="parent"/>, in the course's frame, kept off the course's built surfaces in <paramref name="dry"/>.</summary>
    public void Build(Node3D parent, Dry? dry = null)
    {
        var sea = _sea;
        float y = (float)(_surface + Lift);
        // The sea's grid in the world: north is -z and east is +x, so the map's rows run along +z and its columns along +x.
        var northWest = Scenery.ToGodot(_frame.Point(sea.North, sea.West));
        var southEast = Scenery.ToGodot(_frame.Point(sea.South, sea.East));

#if GG_IOS
        bool seeBed = false;   // (the iPad draws the ground as Low does: an opaque sheet)
#else
        bool seeBed = Graphics.Current != GraphicsQuality.Low;
#endif
        string defines = (seeBed ? "#define SEE_BED\n" : "") + (dry != null ? "#define KEEP_DRY\n" : "") + (sea.Line != null ? "#define HAS_LINE\n" : "");
        var material = new ShaderMaterial { Shader = new Shader { Code = Shader.Replace("shader_type spatial;", "shader_type spatial;\n" + defines) } };
        if (dry is { } keep)
        {
            material.SetShaderParameter("dry_mask", keep.Mask);
            material.SetShaderParameter("dry_origin", new Vector2((float)keep.Area.Min.X, (float)keep.Area.Min.Z));
            material.SetShaderParameter("dry_size", new Vector2((float)(keep.Area.Max.X - keep.Area.Min.X), (float)(keep.Area.Max.Z - keep.Area.Min.Z)));
        }
        material.SetShaderParameter("sea_map", Map(sea));
        material.SetShaderParameter("sea_box", new Vector4(northWest.X, northWest.Z, southEast.X - northWest.X, southEast.Z - northWest.Z));
        material.SetShaderParameter("ripples", new NoiseTexture2D
        {
            Width = 256, Height = 256, Seamless = true, GenerateMipmaps = true, AsNormalMap = true, BumpStrength = 5,
            Noise = new FastNoiseLite { NoiseType = FastNoiseLite.NoiseTypeEnum.Simplex, Frequency = 0.03f, FractalOctaves = 3 },
        });
        material.SetShaderParameter("deep_color", Deep);
        material.SetShaderParameter("shoal_color", Shoal);
        material.SetShaderParameter("land_reach", LandReach);
        material.SetShaderParameter("land_fade", (float)SeaSheet.LandFade);
        if (sea.Line is { } line)
        {
            material.SetShaderParameter("line_map", LineMap(line));
            material.SetShaderParameter("line_box", new Vector3((float)line.Origin.X, (float)line.Origin.Z, (float)ShoreField.Cell));
            material.SetShaderParameter("line_size", new Vector2(line.CountZ, line.CountX));
            material.SetShaderParameter("line_reach", (float)SeaSheet.LineReach);
            material.SetShaderParameter("line_fade", (float)SeaSheet.LineFade);
        }
        // (Where the sheet was raised above the horizon's sea to meet a beach (SeaSheet.Find), the bed is that much deeper under it.)
        double raised = Math.Max(_surface - (sea.Level - _datum), 0);
        material.SetShaderParameter("bed", new Vector4((float)(Lift + _step + raised), (float)Sea.StepFrom, (float)Sea.StepTo, (float)Sea.ShelfSlope));
        material.SetShaderParameter("shelf_width", (float)Sea.ShelfWidth);
        material.SetShaderParameter("lift", (float)Lift);

        // Squares of the grid with sea in or beside them, and from those on the grid's edge a strip running out to
        // the horizon (outward from the grid's middle, so neighboring strips share their sides).
        int nx = (sea.Width + Tile - 1) / Tile, nz = (sea.Height + Tile - 1) / Tile;
        Vector3 Corner(int cx, int cy) => new(
            Mathf.Lerp(northWest.X, southEast.X, Math.Min(cx * Tile, sea.Width) / (float)sea.Width), y,
            Mathf.Lerp(northWest.Z, southEast.Z, Math.Min(cy * Tile, sea.Height) / (float)sea.Height));
        var middle = (northWest + southEast) / 2;
        Vector3 Out(Vector3 from)
        {
            var away = new Vector3(from.X - middle.X, 0, from.Z - middle.Z);
            return from + away * (float)(Reach / away.Length());
        }
        bool Wet(int tx, int ty)
        {
            for (int cy = Math.Max(ty * Tile - 2, 0); cy < Math.Min((ty + 1) * Tile + 2, sea.Height); cy++)
                for (int cx = Math.Max(tx * Tile - 2, 0); cx < Math.Min((tx + 1) * Tile + 2, sea.Width); cx++)
                    if (sea.Shore(cx, cy) > -LandReach - ShoreField.MaxShift) return true;
            return false;
        }
        var verts = new List<Vector3>();
        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d) { verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(a); verts.Add(c); verts.Add(d); }
        for (int ty = 0; ty < nz; ty++)
            for (int tx = 0; tx < nx; tx++)
            {
                if (!Wet(tx, ty)) continue;
                Vector3 a = Corner(tx, ty), b = Corner(tx + 1, ty), c = Corner(tx + 1, ty + 1), d = Corner(tx, ty + 1);
                Quad(a, b, c, d);
                if (ty == 0) Quad(Out(a), Out(b), b, a);
                if (ty == nz - 1) Quad(d, c, Out(c), Out(d));
                if (tx == 0) Quad(Out(a), a, d, Out(d));
                if (tx == nx - 1) Quad(b, Out(b), Out(c), c);
            }
        if (verts.Count == 0) return;

        var normals = new Vector3[verts.Count];
        Array.Fill(normals, Vector3.Up);
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        parent.AddChild(new MeshInstance3D { Mesh = mesh, MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    /// <summary>
    /// A surveyed line's shore as a texture, a texel per grid point (columns along Z, rows along X): distance from the
    /// shore (wu) in red, how much the line decides it in green.
    /// </summary>
    private static ImageTexture LineMap(ShoreField line)
    {
        var values = new float[line.CountX * line.CountZ * 2];
        for (int i = 0; i < line.CountX; i++)
            for (int j = 0; j < line.CountZ; j++)
            {
                values[(i * line.CountZ + j) * 2] = line.Shore(i, j);
                values[(i * line.CountZ + j) * 2 + 1] = line.Weight(i, j);
            }
        var data = new byte[values.Length * sizeof(float)];
        Buffer.BlockCopy(values, 0, data, 0, data.Length);
        return ImageTexture.CreateFromImage(Image.CreateFromData(line.CountZ, line.CountX, false, Image.Format.Rgf, data));
    }

    /// <summary>The sea's grid as a texture, a texel per cell: distance from the shore (wu) in red, how open the water is in green.</summary>
    private static ImageTexture Map(Sea sea)
    {
        var values = new float[sea.Width * sea.Height * 2];
        for (int y = 0; y < sea.Height; y++)
            for (int x = 0; x < sea.Width; x++)
            {
                values[(y * sea.Width + x) * 2] = sea.Shore(x, y);
                values[(y * sea.Width + x) * 2 + 1] = sea.Open(x, y);
            }
        var data = new byte[values.Length * sizeof(float)];
        Buffer.BlockCopy(values, 0, data, 0, data.Length);
        return ImageTexture.CreateFromImage(Image.CreateFromData(sea.Width, sea.Height, false, Image.Format.Rgf, data));
    }
}
