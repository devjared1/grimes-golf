using Godot;
using GrimesGolf.Core.Course;
using GrimesGolf.Core.Storage;

namespace GrimesGolf.Game;

/// <summary>
/// Trees from models made in Blender by <c>tools/trees</c> (see its README): a few species, each in a few builds, read
/// from a pack's folder, <c>res://scenery/trees/&lt;pack&gt;/</c>. Which pack is the course's region's
/// (<see cref="TreePacks"/>, <see cref="UseRegion"/>); where that one isn't here the first pack's trees are drawn, from
/// its own folder or from <c>res://scenery/trees/</c> itself, where it was before packs had folders. Where there are no
/// models at all (they aren't kept in git), on the Low preset and on the iPad, <see cref="TreeFactory"/> draws its own
/// trees as before.
/// <para>
/// Every model is one unit tall and sits inside its kind's <see cref="TreeShape"/>, like the trees built in code, so
/// the instance scale and what a ball meets are unchanged.
/// </para>
/// <para>
/// A tree is drawn one of three ways by how far it is from the camera: the full model (every twig and spray of
/// leaves), a light model (the big limbs and whole boughs on single cards), or a flat card showing a picture of the
/// tree from about the right side (an "impostor": 64 pictures taken around and above it, blended, lit by a matching
/// atlas of normals). Each tree picks for itself in the vertex shader (the distances are shader globals, so a preset
/// change shows at once) and cross-fades with a dither; the patches the trees are grouped in only keep the far-off
/// ones from being sent to the graphics card at all.
/// </para>
/// </summary>
public static class ModelTrees
{
    /// <summary>Patch sizes (wu): small for the full models, which are only worth drawing close by.</summary>
    private const float DetailChunk = 60, ModelChunk = 120, CardChunk = 240;

    /// <summary>The cross-fade between two ways of drawing a tree is this long (wu).</summary>
    private const float Band = 12;

    /// <summary>How far the full model and the light model are drawn (wu) on each preset.</summary>
    private static (float Detail, float Model) Ranges(GraphicsQuality q) => q switch
    {
        GraphicsQuality.Ultra => (110, 420),
        GraphicsQuality.High => (75, 260),
        _ => (50, 170),
    };

    /// <summary>The longest of <see cref="Ranges"/>: patches are kept or dropped by these, whatever the preset.</summary>
    private const float MaxDetail = 110, MaxModel = 420, MinModel = 170;

    /// <summary>
    /// Shared by the three tree shaders: which way of drawing a tree is on at its distance (level 0 the full model,
    /// 1 the light one, 2 the card), and the dither that swaps one for the next. <c>tree_eye</c> is the main camera,
    /// also while shadows are drawn, so a tree's shadow comes from the model that's showing.
    /// </summary>
    private const string LodGlsl = """
        global uniform vec3 tree_eye;
        global uniform vec4 tree_ranges;   // the full model's range, the light model's, the cross-fade's length (wu)
        varying vec2 lod_cut;              // drawn where the dither is at least x and below y
        vec2 lod_window(vec3 base, float which) {
            float d = distance(base, tree_eye);
            float past0 = smoothstep(tree_ranges.x, tree_ranges.x + tree_ranges.z, d);
            float past1 = smoothstep(tree_ranges.y, tree_ranges.y + tree_ranges.z, d);
            return which < 0.5 ? vec2(past0, 2.0) : which < 1.5 ? vec2(past1, past0) : vec2(-1.0, past1);
        }
        bool lod_none(vec2 cut) { return cut.x >= 1.0 || cut.y <= 0.0; }
        void lod_dither(vec2 cut, vec2 frag) {
            float n = fract(52.9829189 * fract(dot(frag, vec2(0.06711056, 0.00583715))));
            if (n < cut.x || n >= cut.y) discard;
        }
        """;

    /// <summary>
    /// Wind in a tree, for vertices in world space: the whole tree leans and rocks with the wind (more the higher up),
    /// and leaves flutter (a vertex's COLOR.g says how freely, COLOR.b sets its own timing).
    /// </summary>
    private const string WindGlsl = """
        global uniform vec4 scenery_wind;   // the way the wind blows (x, z), its speed (mph)
        vec3 tree_wind(vec3 world, vec3 base, float up, float height, float flutter, float phase, float time) {
            float mph = scenery_wind.z;
            float own = dot(base.xz, vec2(0.11, 0.07));
            float strength = 0.25 + mph * 0.09;
            // A slow rock (the trunk) under quicker gusts crossing the course.
            float gust = sin(time * 0.7 + own) * 0.6 + sin(time * 1.9 + dot(world.xz, vec2(0.05, 0.04)) + own * 1.7) * 0.4;
            vec2 along = scenery_wind.xy;
            vec2 sway = (along * (0.35 + 0.65 * gust) + vec2(-along.y, along.x) * 0.35 * sin(time * 1.1 + own * 2.3))
                        * strength * 0.012 * height * up * up;
            float f = flutter * (0.012 + 0.006 * mph);
            float t = time * (2.6 + mph * 0.18) + phase * 6.2832 + own;
            vec3 leaf = vec3(sin(t) * along.x, sin(t * 1.31 + 1.7) * 0.8, sin(t) * along.y) * f
                        + vec3(along.x, -0.25, along.y) * f * 2.0 * (0.5 + 0.5 * gust) * min(mph / 8.0, 1.5);
            return vec3(sway.x, 0.0, sway.y) + leaf;
        }
        """;

    private const string LeafShader = """
        shader_type spatial;
        render_mode cull_disabled, world_vertex_coords;
        uniform sampler2D leaf_c : source_color, filter_linear_mipmap_anisotropic, repeat_disable;
        // r, g: the leaf's own tilt; b: how thick the spray is; a: 0 where the picture is in its own colors (moss, dead fronds)
        uniform sampler2D leaf_n : filter_linear_mipmap, repeat_disable;
        uniform vec3 leaf_color;      // the species' green (linear)
        uniform vec3 leaf_mean;       // the texture's average color (linear): the texture only varies the green around it
        uniform float level = 0.0;
        varying vec3 world_pos;
        varying vec3 tint;
        """ + Scenery.CloudGlsl + TreeFactory.SeeThroughGlsl + LodGlsl + WindGlsl + """
        void vertex() {
            vec3 base = MODEL_MATRIX[3].xyz;
            lod_cut = lod_window(base, level);
            if (lod_none(lod_cut)) {
                VERTEX = base;   // not this model's turn: every triangle shrinks to nothing
            } else {
                vec3 up_axis = MODEL_MATRIX[1].xyz;
                float height = length(up_axis);
                float up = clamp(dot(VERTEX - base, up_axis) / (height * height), 0.0, 1.0);
                VERTEX += tree_wind(VERTEX, base, up, height, COLOR.g, COLOR.b, TIME);
            }
            world_pos = VERTEX;
            tint = INSTANCE_CUSTOM.rgb;
            see_fade = see_through_amount(MODEL_MATRIX);
        }
        void fragment() {
            vec4 t = texture(leaf_c, UV);
            // The texture's smaller copies blur thin leaves and needles away to nothing; making up for it by how small
            // a copy is in use keeps a far crown as full as a near one.
            float small = max(textureQueryLod(leaf_c, UV).y, 0.0);
            if (t.a * (1.0 + 0.55 * small) < 0.4) discard;
            lod_dither(lod_cut, FRAGCOORD.xy);
            see_through(see_fade, FRAGCOORD.xy);
            // The normals lean out of the crown, the same on both sides of a card, so the crown shades as one mass.
            if (!FRONT_FACING) NORMAL = -NORMAL;
            vec4 n = texture(leaf_n, UV);
            // The leaves' picture only varies the species' green round its average; moss and dead fronds keep their own.
            vec3 c = mix(t.rgb, leaf_color * clamp(t.rgb / leaf_mean, 0.3, 2.2), n.a) * COLOR.r * tint;
            c *= cloud_light(world_pos, TIME, PROJECTION_MATRIX);
            ALBEDO = c;
            float thick = n.b;
            BACKLIGHT = c * mix(0.5, 0.2, thick);
            ROUGHNESS = 0.8;
            SPECULAR = 0.12;
        }
        """;

    private const string BarkShader = """
        shader_type spatial;
        render_mode world_vertex_coords;
        uniform sampler2D bark_c : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform vec3 bark_color;
        uniform float textured = 0.0;
        uniform float level = 0.0;
        """ + TreeFactory.SeeThroughGlsl + LodGlsl + WindGlsl + """
        void vertex() {
            vec3 base = MODEL_MATRIX[3].xyz;
            lod_cut = lod_window(base, level);
            if (lod_none(lod_cut)) {
                VERTEX = base;
            } else {
                vec3 up_axis = MODEL_MATRIX[1].xyz;
                float height = length(up_axis);
                float up = clamp(dot(VERTEX - base, up_axis) / (height * height), 0.0, 1.0);
                VERTEX += tree_wind(VERTEX, base, up, height, 0.0, 0.0, TIME);
            }
            see_fade = see_through_amount(MODEL_MATRIX);
        }
        void fragment() {
            lod_dither(lod_cut, FRAGCOORD.xy);
            see_through(see_fade, FRAGCOORD.xy);
            vec3 c = bark_color * COLOR.r;
            if (textured > 0.5) {
                // The photo only varies the species' bark color: divided by its own average (its smallest copy).
                vec3 t = texture(bark_c, UV).rgb;
                vec3 mean = max(textureLod(bark_c, UV, 12.0).rgb, vec3(0.02));
                c *= clamp(t / mean, 0.25, 2.5);
                // The photo's light and dark as ridges and furrows.
                float h = dot(t, vec3(0.33));
                vec3 bump = vec3(dFdx(h), dFdy(h), 0.0) * 1.5;
                NORMAL = normalize(NORMAL - bump);
            }
            ALBEDO = c;
            ROUGHNESS = 0.95;
            SPECULAR = 0.15;
        }
        """;

    private const string CardShader = """
        shader_type spatial;
        render_mode cull_disabled;
        uniform sampler2D imp_c : source_color, filter_linear_mipmap, repeat_disable;
        uniform sampler2D imp_n : filter_linear_mipmap, repeat_disable;
        uniform float frames = 8.0;
        uniform float span = 1.36;
        uniform vec3 center = vec3(0.0, 0.5, 0.0);
        varying vec3 world_pos;
        varying vec3 tint;
        varying vec3 offset;            // this point of the card, from the tree's center, in the model's own space
        varying flat vec3 toward;       // the way to the camera, in the model's own space
        varying flat vec3 n0;           // the model's normals to view space, column by column
        varying flat vec3 n1;
        varying flat vec3 n2;
        """ + Scenery.CloudGlsl + TreeFactory.SeeThroughGlsl + LodGlsl + """
        vec3 frame_view(vec2 cell) {
            vec2 e = (cell + 0.5) / frames * 2.0 - 1.0;
            vec2 t = vec2(e.x + e.y, e.x - e.y) * 0.5;
            return normalize(vec3(t.x, 1.0 - abs(t.x) - abs(t.y), t.y));
        }
        void vertex() {
            mat3 m = mat3(MODEL_MATRIX);
            vec3 base = MODEL_MATRIX[3].xyz;
            lod_cut = lod_window(base, 2.0);
            vec3 d = inverse(m) * (tree_eye - (base + m * center));
            d = normalize(d);
            d.y = max(d.y, 0.02);       // (there are no pictures from below)
            d = normalize(d + vec3(1e-4, 0.0, 0.0));
            vec3 right = normalize(cross(vec3(0.0, 1.0, 0.0), d));
            vec3 up = cross(d, right);
            offset = lod_none(lod_cut) ? vec3(0.0) : (right * VERTEX.x + up * VERTEX.y) * span;
            toward = d;
            VERTEX = center + offset;
            NORMAL = d;
            world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
            tint = INSTANCE_CUSTOM.rgb;
            // Normals cross a stretched model by the inverse of its stretch (twice over, the model's own included).
            mat3 to_view = mat3(VIEW_MATRIX) * m;
            n0 = to_view[0] / dot(m[0], m[0]);
            n1 = to_view[1] / dot(m[1], m[1]);
            n2 = to_view[2] / dot(m[2], m[2]);
            see_fade = see_through_amount(MODEL_MATRIX);
        }
        void fragment() {
            // The four pictures taken from nearest this side, each laid where its own camera saw the tree.
            vec3 d = toward;
            vec2 t = d.xz / (abs(d.x) + abs(d.y) + abs(d.z));
            vec2 g = (vec2(t.x + t.y, t.x - t.y) * 0.5 + 0.5) * frames - 0.5;
            vec2 g0 = floor(g);
            vec2 f = g - g0;
            vec4 color = vec4(0.0);
            vec3 normal = vec3(0.0);
            float total = 0.0;
            for (int k = 0; k < 4; k++) {
                vec2 corner = vec2(float(k & 1), float(k >> 1));
                vec2 cell = clamp(g0 + corner, vec2(0.0), vec2(frames - 1.0));
                float w = (corner.x > 0.5 ? f.x : 1.0 - f.x) * (corner.y > 0.5 ? f.y : 1.0 - f.y);
                vec3 dk = frame_view(cell);
                vec3 rk = normalize(cross(vec3(0.0, 1.0, 0.0), dk));
                vec3 uk = cross(dk, rk);
                vec2 q = vec2(dot(offset, rk), dot(offset, uk)) / span;
                if (abs(q.x) > 0.49 || abs(q.y) > 0.49) continue;
                vec2 uv = (cell + vec2(0.5 + q.x, 0.5 - q.y)) / frames;
                vec4 c = texture(imp_c, uv);
                color += vec4(c.rgb * c.a, c.a) * w;
                normal += (texture(imp_n, uv).rgb * 2.0 - 1.0) * c.a * w;
                total += w;
            }
            if (total < 0.01 || color.a / total < 0.45) discard;
            lod_dither(lod_cut, FRAGCOORD.xy);
            see_through(see_fade, FRAGCOORD.xy);
            vec3 c = color.rgb / color.a * tint * cloud_light(world_pos, TIME, PROJECTION_MATRIX);
            ALBEDO = c;
            BACKLIGHT = c * 0.4;
            ROUGHNESS = 0.7;
            SPECULAR = 0.2;
            NORMAL = normalize(n0 * normal.x + n1 * normal.y + n2 * normal.z);
        }
        """;

    private sealed record Model(Mesh Detail, Mesh Light, ShaderMaterial Card);

    /// <summary>A pack's models: its list, and the model of each species' each build (null where its files aren't all there).</summary>
    private sealed record Pack(TreeCatalog Catalog, Model?[][] Models);

    private static bool _globals;
    /// <summary>The packs looked for so far, by folder; null for one that wasn't there or couldn't be read.</summary>
    private static readonly Dictionary<string, Pack?> Packs = [];
    private static Region _region = Region.Southeast;
    private static readonly List<ShaderMaterial> Materials = [];
    private static Mesh? _card;

    private static (double Lat, double Lon)? _place;

    /// <summary>
    /// The trees made from now on are a region's (the course about to be built; the range keeps the first region's), and
    /// of the species that grow at the course's place in it (latitude and longitude; null where it isn't known).
    /// </summary>
    public static void UseRegion(Region region, (double Lat, double Lon)? place = null) => (_region, _place) = (region, place);

    /// <summary>
    /// The models to draw trees with, each pack loaded the first time it's wanted: the region's own, or failing that
    /// the first pack's (<see cref="TreePacks.Folders"/>). Null when none are to be used (no models here, the Low
    /// preset, the iPad).
    /// </summary>
    private static Pack? Current
    {
        get
        {
#if GG_IOS
            return null;
#else
            if (Graphics.Current == GraphicsQuality.Low) return null;
            foreach (string folder in TreePacks.Folders(_region))
                if (PackIn(folder) is { } pack) return pack;
            return null;
#endif
        }
    }

    /// <summary>The pack in a folder of the project (<c>scenery/trees/…/</c>), loaded the first time it's asked for.</summary>
    private static Pack? PackIn(string folder)
    {
        if (!Packs.TryGetValue(folder, out var pack))
        {
            try
            {
                pack = Load("res://" + folder);
            }
            catch (Exception ex)
            {
                GD.PushWarning($"The tree models in {folder} couldn't be loaded ({ex.Message}).");
                pack = null;
            }
            Packs[folder] = pack;
        }
        return pack;
    }

    /// <summary>Species asked for by name that no pack here has, each told once.</summary>
    private static readonly HashSet<string> Missing = [];

    /// <summary>
    /// Plants the trees a course's landmarks name (<see cref="CourseTree.Species"/>), each as its species from whichever
    /// pack here has it, region's or not (so a Monterey cypress can stand on any course once the Pacific pack is
    /// here). A species no pack has is drawn as the nearest there is (a conifer as a conifer, a broadleaf or palm as a
    /// broadleaf, from the region's pack), and said so in the log. Returns the trees it couldn't draw at all (no models
    /// in use) for <see cref="TreeFactory"/>.
    /// </summary>
    internal static List<CourseTree> PlantNamed(Node3D parent, IReadOnlyList<(Transform3D Xform, CourseTree Tree)> trees)
    {
        if (trees.Count == 0 || Current is not { } home) return trees.Select(t => t.Tree).ToList();
        // The region's pack first, then the others (each loaded only once a tree asks for a species it doesn't have).
        string root = "res://" + TreePacks.Root;
        var folders = DirAccess.DirExistsAbsolute(root) ? DirAccess.GetDirectoriesAt(root).Order().Select(d => TreePacks.Root + d + "/").Append(TreePacks.Root).ToList() : [];
        IEnumerable<Pack> Candidates() => folders.Select(PackIn).OfType<Pack>().Prepend(home).Distinct();

        var rest = new List<CourseTree>();
        var byModel = new Dictionary<Model, List<(Transform3D Xform, Color Tint)>>();
        foreach (var (xform, tree) in trees)
        {
            var form = TreeShape.FormOf(tree, default);   // (a named tree's form is its species', anywhere)
            double aspect = TreeShape.Width(tree, form) / Math.Max(tree.Height, 0.1);
            Model? model = null;
            foreach (var pack in Candidates())
            {
                int s = pack.Catalog.Species.ToList().FindIndex(sp => sp.Id == tree.Species);
                if (s < 0) continue;
                var variants = pack.Catalog.Species[s].Variants;
                // The build most like the tree, of those whose files are all here.
                model = Enumerable.Range(0, variants.Count).Where(v => pack.Models[s][v] != null)
                    .OrderBy(v => Math.Abs(Math.Log(variants[v].Aspect / aspect))).Select(v => pack.Models[s][v]).FirstOrDefault();
                if (model != null) break;
            }
            if (model == null)
            {
                if (tree.Species != null && Missing.Add(tree.Species))
                    GD.Print($"Landmarks: no tree pack here has {tree.Species}; drawing the nearest {form.ToString().ToLowerInvariant()} there is.");
                if (home.Catalog.Choose(xform.Origin.X, xform.Origin.Z, form, aspect, place: _place) is { } pick)
                    model = home.Models[pick.Species][pick.Variant];
            }
            if (model == null) { rest.Add(tree); continue; }
            if (!byModel.TryGetValue(model, out var list)) byModel[model] = list = new();
            list.Add((xform, Colors.White));
        }

        _card ??= new QuadMesh { Size = Vector2.One };
        foreach (var (model, planted) in byModel)
        {
            Add(parent, model.Detail, null, planted, DetailChunk, 0, MaxDetail + Band, shadows: true);
            Add(parent, model.Light, null, planted, ModelChunk, Ranges(GraphicsQuality.Medium).Detail, MaxModel + Band, shadows: true);
            Add(parent, _card, model.Card, planted, CardChunk, MinModel, 0, shadows: false);
        }
        return rest;
    }

    /// <summary>
    /// Whether this is a project that has built tree models itself (<c>tools/trees/build.ps1</c>): it draws those,
    /// and downloads none.
    /// </summary>
    internal static bool BuiltHere()
    {
        string root = "res://" + TreePacks.Root;
        if (!DirAccess.DirExistsAbsolute(root)) return false;
        return Godot.FileAccess.FileExists(root + TreePacks.CatalogFile)
            || DirAccess.GetDirectoriesAt(root).Any(pack => Godot.FileAccess.FileExists($"{root}{pack}/{TreePacks.CatalogFile}"));
    }

    /// <summary>Models that weren't there before may be now (a scenery pack arrived): the next trees made look again.</summary>
    public static void LookAgain()
    {
        foreach (string folder in Packs.Where(p => p.Value == null).Select(p => p.Key).ToList()) Packs.Remove(folder);
    }

    /// <summary>Sets how far each way of drawing a tree reaches for a graphics preset.</summary>
    public static void SetQuality(GraphicsQuality q)
    {
        EnsureGlobals();
        var (detail, model) = Ranges(q);
        RenderingServer.GlobalShaderParameterSet("tree_ranges", new Vector4(detail, model, Band, 0));
    }

    /// <summary>Where the camera is, for the trees to choose their detail by. Call each frame.</summary>
    public static void SetEye(Vector3 eye)
    {
        EnsureGlobals();
        RenderingServer.GlobalShaderParameterSet("tree_eye", eye);
    }

    /// <summary>The wind in the trees: the way it blows (a heading, radians; null = calm) and its speed.</summary>
    public static void SetWind(double? blowsToward, double mph)
    {
        EnsureGlobals();
        var along = blowsToward is { } h ? new Vector2((float)Math.Sin(h), (float)-Math.Cos(h)) : new Vector2(0.8f, 0.6f);
        Wind = (along, blowsToward == null ? 0 : (float)mph);
        RenderingServer.GlobalShaderParameterSet("scenery_wind", new Vector4(along.X, along.Y, Wind.Mph, 0));
    }

    /// <summary>The wind as last set: the way it blows (Godot x, z) and its speed (0 = calm).</summary>
    public static (Vector2 Along, float Mph) Wind { get; private set; } = (new Vector2(0.8f, 0.6f), 0);

    internal static void EnsureGlobals()
    {
        if (_globals) return;
        _globals = true;
        var (detail, model) = Ranges(Graphics.Current);
        RenderingServer.GlobalShaderParameterAdd("tree_eye", RenderingServer.GlobalShaderParameterType.Vec3, Vector3.Zero);
        RenderingServer.GlobalShaderParameterAdd("tree_ranges", RenderingServer.GlobalShaderParameterType.Vec4, new Vector4(detail, model, Band, 0));
        RenderingServer.GlobalShaderParameterAdd("scenery_wind", RenderingServer.GlobalShaderParameterType.Vec4, new Vector4(0.8f, 0.6f, 0, 0));
    }

    /// <summary>The see-through uniforms of every tree material made here (see <see cref="TreeFactory.SeeThrough"/>).</summary>
    internal static IEnumerable<ShaderMaterial> SeeThroughMaterials => Materials;

    /// <summary>The pack in a folder (<c>res://…/</c>), or null if there's none there that can be drawn.</summary>
    private static Pack? Load(string folder)
    {
        if (!Godot.FileAccess.FileExists(folder + TreePacks.CatalogFile)) return null;
        var catalog = TreeCatalog.Parse(Godot.FileAccess.GetFileAsString(folder + TreePacks.CatalogFile));
        if (catalog == null) return null;
        EnsureGlobals();

        var leaf = new Shader { Code = LeafShader };
        var bark = new Shader { Code = BarkShader };
        var card = new Shader { Code = CardShader };
        var barkPhotos = new Dictionary<string, Texture2D?>();
        var models = new Model?[catalog.Species.Count][];
        bool any = false;
        for (int s = 0; s < catalog.Species.Count; s++)
        {
            var sp = catalog.Species[s];
            models[s] = new Model?[sp.Variants.Count];
            var leafC = Texture(folder + sp.Id + "_leaf_c.png");
            var leafN = Texture(folder + sp.Id + "_leaf_n.png");
            if (leafC == null || leafN == null) continue;
            if (!barkPhotos.TryGetValue(sp.Bark, out var photo))
                barkPhotos[sp.Bark] = photo = Texture(folder + "bark/" + sp.Bark + ".jpg");

            var leafColor = new Vector3(sp.LeafColor[0], sp.LeafColor[1], sp.LeafColor[2]);
            var mean = new Color(sp.LeafMean[0], sp.LeafMean[1], sp.LeafMean[2]).SrgbToLinear();
            ShaderMaterial Leaves(int level)
            {
                var m = Keep(new ShaderMaterial { Shader = leaf });
                m.SetShaderParameter("leaf_c", leafC);
                m.SetShaderParameter("leaf_n", leafN);
                m.SetShaderParameter("leaf_color", leafColor);
                m.SetShaderParameter("leaf_mean", new Vector3(mean.R, mean.G, mean.B));
                m.SetShaderParameter("level", (float)level);
                return m;
            }
            ShaderMaterial Bark(int level)
            {
                var m = Keep(new ShaderMaterial { Shader = bark });
                m.SetShaderParameter("bark_color", new Vector3(sp.BarkColor[0], sp.BarkColor[1], sp.BarkColor[2]));
                if (photo != null) m.SetShaderParameter("bark_c", photo);
                m.SetShaderParameter("textured", photo != null ? 1f : 0f);
                m.SetShaderParameter("level", (float)level);
                return m;
            }
            var materials = new[] { (Bark(0), Leaves(0)), (Bark(1), Leaves(1)) };

            for (int v = 0; v < sp.Variants.Count; v++)
            {
                string id = sp.Variants[v].Id;
                var impC = Texture(folder + id + "_imp_c.png");
                var impN = Texture(folder + id + "_imp_n.png");
                if (impC == null || impN == null || !ResourceLoader.Exists(folder + id + ".glb")) continue;
                var scene = ResourceLoader.Load<PackedScene>(folder + id + ".glb")?.Instantiate();
                if (scene == null) continue;
                var meshes = new Mesh?[2];
                for (int level = 0; level < 2; level++)
                {
                    if (scene.FindChild("lod" + level, true, false) is not MeshInstance3D { Mesh: { } mesh }) continue;
                    for (int i = 0; i < mesh.GetSurfaceCount(); i++)
                    {
                        string name = mesh.SurfaceGetMaterial(i)?.ResourceName ?? "";
                        mesh.SurfaceSetMaterial(i, name.StartsWith("leaves") ? materials[level].Item2 : materials[level].Item1);
                    }
                    meshes[level] = mesh;
                }
                scene.Free();
                if (meshes[0] == null || meshes[1] == null) continue;

                var cardMaterial = Keep(new ShaderMaterial { Shader = card });
                cardMaterial.SetShaderParameter("imp_c", impC);
                cardMaterial.SetShaderParameter("imp_n", impN);
                cardMaterial.SetShaderParameter("frames", (float)catalog.Frames);
                cardMaterial.SetShaderParameter("span", (float)catalog.Span);
                cardMaterial.SetShaderParameter("center", new Vector3((float)catalog.Center.X, (float)catalog.Center.Y, (float)catalog.Center.Z));
                models[s][v] = new Model(meshes[0]!, meshes[1]!, cardMaterial);
                any = true;
            }
        }
        return any ? new Pack(catalog, models) : null;
    }

    private static ShaderMaterial Keep(ShaderMaterial m)
    {
        Materials.Add(m);
        return m;
    }

    private static Texture2D? Texture(string path) => ResourceLoader.Exists(path) ? ResourceLoader.Load<Texture2D>(path) : null;

    /// <summary>
    /// Plants the trees there are models for and returns the rest (all of them when the models aren't in use) for
    /// <see cref="TreeFactory"/> to draw itself. <c>Xform</c> stands a one-unit mesh in its place, at its size.
    /// </summary>
    internal static List<T> Plant<T>(Node3D parent, List<T> plants, Func<T, (Transform3D Xform, float Height, float Width, TreeForm Form, float Shade, bool Wet)> of)
    {
        if (plants.Count == 0 || Current is not { } pack) return plants;
        var catalog = pack.Catalog;
        var rest = new List<T>();
        var byModel = new Dictionary<Model, List<(Transform3D Xform, Color Tint)>>();
        foreach (var plant in plants)
        {
            var (xform, height, width, form, shade, wet) = of(plant);
            // (Godot's x and z here; any fixed mapping of the spot does.) A palm where the pack has none is left to
            // TreeFactory, which draws it as a palm: never as another form, with a crown where the ball meets none.
            var pick = catalog.Choose(xform.Origin.X, xform.Origin.Z, form, width / height, height, wet, _place);
            if (pick == null || pack.Models[pick.Value.Species][pick.Value.Variant] is not { } model)
            {
                rest.Add(plant);
                continue;
            }
            // Each tree a little lighter or darker, and yellower or bluer, than its neighbors.
            float warm = Mathf.PosMod(xform.Origin.X * 0.731f + xform.Origin.Z * 0.377f, 1f) - 0.5f;
            var tint = new Color(1 + 0.14f * shade + 0.12f * warm, 1 + 0.12f * shade, 1 + 0.1f * shade - 0.12f * warm);
            if (!byModel.TryGetValue(model, out var list)) byModel[model] = list = new();
            list.Add((xform, tint));
        }

        _card ??= new QuadMesh { Size = Vector2.One };
        foreach (var (model, trees) in byModel)
        {
            // Each patch is kept while any tree in it could be drawing that way (on any preset), and no longer.
            Add(parent, model.Detail, null, trees, DetailChunk, 0, MaxDetail + Band, shadows: true);
            Add(parent, model.Light, null, trees, ModelChunk, Ranges(GraphicsQuality.Medium).Detail, MaxModel + Band, shadows: true);
            Add(parent, _card, model.Card, trees, CardChunk, MinModel, 0, shadows: false);
        }
        return rest;
    }

    private static void Add(Node3D parent, Mesh mesh, Material? material, List<(Transform3D Xform, Color Tint)> trees, float chunk, float from, float to, bool shadows)
    {
        foreach (var group in trees.GroupBy(t => ((int)Mathf.Floor(t.Xform.Origin.X / chunk), (int)Mathf.Floor(t.Xform.Origin.Z / chunk))))
        {
            var list = group.ToList();
            var mm = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseCustomData = true,
                Mesh = mesh,
                InstanceCount = list.Count,
            };
            var box = new Aabb(list[0].Xform.Origin, Vector3.Zero);
            for (int i = 0; i < list.Count; i++)
            {
                mm.SetInstanceTransform(i, list[i].Xform);
                mm.SetInstanceCustomData(i, list[i].Tint);
                var scale = list[i].Xform.Basis.Scale;
                // Room for the widest crown, a lean and the wind.
                box = box.Merge(new Aabb(list[i].Xform.Origin - new Vector3(scale.X, 1, scale.X) * 0.8f, new Vector3(scale.X * 1.6f, scale.Y * 1.1f + 1, scale.X * 1.6f)));
            }
            mm.CustomAabb = box;
            // Ranges are measured from the patch's middle: a tree at its corner can be this much nearer or further.
            float reach = box.Size.Length() / 2;
            parent.AddChild(new MultiMeshInstance3D
            {
                Multimesh = mm,
                MaterialOverride = material,
                CastShadow = shadows ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
                VisibilityRangeBegin = Mathf.Max(0, from - reach),
                VisibilityRangeEnd = to > 0 ? to + reach : 0,
            });
        }
    }
}
