using Godot;
using GrimesGolf.Core.Course;
using GrimesGolf.Core.Storage;

namespace GrimesGolf.Game;

/// <summary>
/// What stands on native ground: rocks, low brush and clumps of dry grass on the desert floor (<see cref="Lie.Desert"/>),
/// and clumps of wiregrass on waste sand (<see cref="Lie.Waste"/>). Scenery only: a ball passes through all of it, and
/// the lie is what the ground is. Each thing's place comes from a hash of the grid cell it is in, so a course looks the
/// same every time it is shown, and each is tested with <see cref="Hole.LieAt"/>, so none stands on turf, sand, a path
/// or in water. Only the ground within reach of the holes is filled (most of a desert course is desert), in square
/// chunks that the renderer leaves out when they are off screen or too far off to see. How much there is follows the
/// graphics quality; the Low preset and the iPad have none.
/// </summary>
public partial class NativeScatter : Node3D
{
    private const string ShaderCode = """
        shader_type spatial;
        render_mode CULL_MODE;
        uniform float sway = 0.0;        // how far the top moves in the wind, as a part of the thing's height
        uniform float upright = 0.0;     // how far the normals lean to straight up: leaves light evenly, rocks keep their faces
        varying vec3 tint;
        varying vec3 world_pos;
        """ + Scenery.CloudGlsl + Scenery.ShadeGlsl + """
        void vertex() {
            // UV.y is how high up the thing a vertex is (0 at the ground, 1 at the top): darker at the foot, where
            // the thing shades itself and the ground, since none of this casts a shadow.
            float up = UV.y;
            vec3 foot = MODEL_MATRIX[3].xyz;
            if (sway > 0.0) {
                float gust = sin(TIME * 1.3 + foot.x * 0.35 + foot.z * 0.21) * 0.6 + sin(TIME * 3.1 + foot.x * 1.7) * 0.4;
                VERTEX.x += gust * sway * up * up;
                VERTEX.z += gust * sway * 0.4 * up * up;
            }
            world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
            NORMAL = normalize(mix(NORMAL, vec3(0.0, 1.0, 0.0), upright));
            tint = COLOR.rgb * mix(0.5, 1.08, up) * ground_shade_at(foot) * mix(1.0, 0.76, ground_wet);
        }
        void fragment() {
            if (!FRONT_FACING) NORMAL = -NORMAL;
            ALBEDO = tint * cloud_light(world_pos, TIME, PROJECTION_MATRIX);
            ROUGHNESS = 0.95;
            SPECULAR = 0.1;
        }
        """;

    /// <summary>
    /// How much stands on the ground at a graphics quality: <c>Density</c> beside High's (1), how far from a hole's
    /// line anything is put (<c>Reach</c>, wu), how far off the small things (rocks, grass) and the brush are still
    /// drawn, and the most of any one kind.
    /// </summary>
    private sealed record Detail(float Density, float Reach, float SmallRange, float BrushRange, int Most);

    private static Detail? DetailFor(GraphicsQuality q)
    {
#if GG_IOS
        return null;
#else
        return q switch
        {
            GraphicsQuality.Low => null,
            GraphicsQuality.Medium => new(0.5f, 100, 110, 220, 20000),
            GraphicsQuality.High => new(1f, 130, 160, 320, 45000),
            _ => new(1.5f, 160, 220, 450, 80000),
        };
#endif
    }

    /// <summary>The meshes there are, in the order <see cref="_meshes"/> holds them.</summary>
    private enum Model { Rock, Boulder, Pebble, Creosote, Sage, Tuft }

    /// <summary>
    /// One kind of thing: the lie it stands on, a candidate every <c>Spacing</c> wu (at High) of which <c>Keep</c> stay
    /// where the ground is thick with them, its height or width (wu), and how far it must be from anything mown or built.
    /// </summary>
    private sealed record Kind(Lie On, float Spacing, float Keep, float Smallest, float Largest, float Clear, int Salt);

    private static readonly Kind
        Rocks = new(Lie.Desert, 2.2f, 0.5f, 0.10f, 0.42f, 0.3f, 11),
        Brush = new(Lie.Desert, 3.1f, 0.6f, 0.55f, 1.0f, 0.8f, 23),
        DryGrass = new(Lie.Desert, 2.6f, 0.45f, 0.22f, 0.5f, 0.3f, 37),
        Wiregrass = new(Lie.Waste, 1.7f, 0.5f, 0.3f, 0.7f, 0.5f, 53);

    private const float ChunkSize = 80;
    /// <summary>Cell of the grid that holds how far each part of the course is from a hole, wu.</summary>
    private const double NearCell = 10;
    /// <summary>Floats for one instance: a 3×4 transform, then its color.</summary>
    private const int Stride = 16;

    private readonly Course _course;
    private readonly Hole _hole;
    private readonly Terrain _terrain;
    private GraphicsQuality? _builtFor;
    private Task<Dictionary<(int X, int Z, Model Model), List<float>>>? _placing;
    private Detail? _detail;
    private Mesh[]? _meshes;
    private ShaderMaterial? _plants, _stone;

    /// <param name="hole">The hole being shown; on a mapped course any of them, as they share their feature lists.</param>
    public NativeScatter(Course course, Hole hole, Terrain terrain)
    {
        _course = course;
        _hole = hole;
        _terrain = terrain;
    }

    // Godot needs a parameterless constructor for scripts it may instantiate itself.
    public NativeScatter() : this(null!, null!, null!) { }

    /// <summary>Whether a course has any ground that something stands on (most have none, and need no node).</summary>
    public static bool Wanted(Hole hole) => Wanted(Lie.Desert, hole) || Wanted(Lie.Waste, hole);

    public override void _Process(double delta)
    {
        if (_terrain == null) return;
        if (_builtFor != Graphics.Current) Rebuild(Graphics.Current);
        if (_placing is not { IsCompleted: true } placing) return;
        _placing = null;
        if (placing.IsCompletedSuccessfully) Show(placing.Result);
        else GD.PushWarning($"Native scatter: {placing.Exception?.GetBaseException().Message}");
    }

    private void Rebuild(GraphicsQuality q)
    {
        _builtFor = q;
        foreach (var child in GetChildren()) child.QueueFree();
        _placing = null;
        _detail = DetailFor(q);
        if (_detail is not { } detail) return;

        // Everything the placing reads is gathered here: it runs beside the game (a desert course has a hundred
        // thousand places to test), and a course's trees and the region's look belong to the main thread.
        var trees = new HashSet<(int, int)>();
        foreach (var tree in _course.StandingTrees ?? [])
            trees.Add(((int)Math.Floor(tree.At.X), (int)Math.Floor(tree.At.Z)));
        var holes = _course.SharedLayout ? _course.Holes : [_hole];
        var look = Scenery.Look;
        var (course, hole, terrain) = (_course, _hole, _terrain);
        _ = course.TeePads;   // (worked out here, once, rather than beside the game)
        _placing = Task.Run(() => Place(course, hole, holes, terrain, trees, look, detail));
    }

    private void Show(Dictionary<(int X, int Z, Model Model), List<float>> chunks)
    {
        if (_detail is not { } detail) return;
        _meshes ??= [BuildRock(3, 1), BuildRock(8, 1), BuildRock(5, 0), BuildBrush(21, 9, 7, 40, 0.17f, 0.5f, 0), BuildBrush(34, 6, 4, 12, 0.24f, 0.85f, 1), GrassPatch.BuildTuft(blades: 12, segments: 2)];
        _plants ??= Material(plant: true);
        _stone ??= Material(plant: false);
        foreach (var ((_, _, model), buffer) in chunks)
        {
            bool rock = model is Model.Rock or Model.Boulder or Model.Pebble, brush = model is Model.Creosote or Model.Sage;
            var mm = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                Mesh = _meshes[(int)model],
                InstanceCount = buffer.Count / Stride,
            };
            mm.Buffer = buffer.ToArray();
            AddChild(new MultiMeshInstance3D
            {
                Multimesh = mm,
                MaterialOverride = rock ? _stone : _plants,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                // (Measured to the chunk's middle, so half a chunk is added: its near edge is in range before it shows.)
                VisibilityRangeEnd = (brush ? detail.BrushRange : detail.SmallRange) + ChunkSize / 2,
            });
        }
    }

    internal static ShaderMaterial Material(bool plant)
    {
        var m = new ShaderMaterial { Shader = new Shader { Code = ShaderCode.Replace("CULL_MODE", plant ? "cull_disabled" : "cull_back") } };
        m.SetShaderParameter("sway", plant ? 0.05f : 0f);
        m.SetShaderParameter("upright", plant ? 0.6f : 0f);
        return m;
    }

    // ---- where things go ---------------------------------------------------------------------------

    /// <summary>
    /// Every instance, by chunk and model, as a <see cref="MultiMesh"/> buffer. Touches nothing of the scene, so it can
    /// run on another thread.
    /// </summary>
    private static Dictionary<(int X, int Z, Model Model), List<float>> Place(
        Course course, Hole hole, IReadOnlyList<Hole> holes, Terrain terrain, HashSet<(int, int)> trees, RegionLook look, Detail detail)
    {
        // Asked for the lie of every stone, the course's own shapes are slow (a mapped rough runs to thousands of
        // points): these are the same shapes, sorted beforehand so that only what is near a point is looked at.
        var ground = hole with
        {
            // The ground is drawn the same on both sides of the out-of-bounds line, so what stands on it is too.
            Boundary = null, Bounds = terrain.Area,
            Fairways = Quick(hole.Fairways), Greens = Quick(hole.Greens), Bunkers = Quick(hole.Bunkers), Water = Quick(hole.Water),
            Tees = Quick(hole.Tees), CartPaths = Quick(hole.CartPaths), Bridges = Quick(hole.Bridges), Turf = Quick(hole.Turf),
            NativeAreas = hole.NativeAreas.Select(a => a with { Shape = Quick(a.Shape) }).ToList(),
        };
        // Where the map doesn't mark the grass, it runs out from every hole's tee as well as this one's (as the ground is drawn).
        double teeGrass = Hole.TeeBoxRadius + (hole.Turf.Count > 0 ? 1 : Hole.NativeFrom);
        var near = new NearGrid(holes, terrain.Area, detail.Reach);
        // Nothing stands on or right beside a tee box (the grass round a tee is mown): see TeeGround.
        var pads = course.TeePads;
        // Nor on a building: by squares of the course, as there can be a thousand of them.
        const double BuildingCell = 40;
        var buildings = new Dictionary<(int, int), List<Polygon>>();
        foreach (var b in course.Buildings)
        {
            var box = b.Footprint.Box.Expand(1);
            for (int bi = (int)Math.Floor(box.Min.X / BuildingCell); bi <= (int)Math.Floor(box.Max.X / BuildingCell); bi++)
                for (int bj = (int)Math.Floor(box.Min.Z / BuildingCell); bj <= (int)Math.Floor(box.Max.Z / BuildingCell); bj++)
                    (buildings.TryGetValue((bi, bj), out var list) ? list : buildings[(bi, bj)] = []).Add(b.Footprint);
        }
        bool OnBuilding(P2 p) => buildings.TryGetValue(((int)Math.Floor(p.X / BuildingCell), (int)Math.Floor(p.Z / BuildingCell)), out var list) && list.Any(f => f.IsNear(p, 1));

        Color C(Rgb c) => Scenery.ColorOf(c);
        var (desertA, desertB) = look.Ground(NativeGround.Desert);
        var (sandA, _) = look.Ground(NativeGround.Sand);
        // Stone is the ground's own color, grayer; the plants are pulled toward the ground so they belong to it.
        Color olive = new Color(0.34f, 0.40f, 0.17f).Lerp(C(desertA), 0.15f), oliveDark = new Color(0.24f, 0.31f, 0.14f).Lerp(C(desertA), 0.15f);
        Color sage = new Color(0.52f, 0.55f, 0.43f).Lerp(C(desertB), 0.2f), sageDark = new Color(0.40f, 0.44f, 0.32f).Lerp(C(desertB), 0.2f);
        Color straw = new Color(0.68f, 0.60f, 0.36f).Lerp(C(desertB), 0.3f), strawDark = new Color(0.50f, 0.44f, 0.25f).Lerp(C(desertA), 0.3f);
        Color wire = new Color(0.44f, 0.46f, 0.23f).Lerp(C(sandA), 0.15f), wireDry = new Color(0.67f, 0.61f, 0.37f).Lerp(C(sandA), 0.15f);

        var chunks = new Dictionary<(int X, int Z, Model Model), List<float>>();
        foreach (var kind in new[] { Rocks, Brush, DryGrass, Wiregrass })
        {
            if (!Wanted(kind.On, hole)) continue;
            double spacing = kind.Spacing / Math.Sqrt(detail.Density);
            // Sand is here and there, and only what the map marks: nowhere else needs asking.
            var within = kind.On == Lie.Waste ? hole.NativeAreas.Where(a => a.Kind == NativeGround.Sand).Select(a => a.Shape.Box).ToList() : null;
            var box = near.Box;
            int i0 = (int)Math.Floor(box.Min.X / spacing), i1 = (int)Math.Ceiling(box.Max.X / spacing);
            int j0 = (int)Math.Floor(box.Min.Z / spacing), j1 = (int)Math.Ceiling(box.Max.Z / spacing);
            var rows = new List<(P2 At, int I, int J, float Pick)>[Math.Max(0, i1 - i0)];
            // A row of cells to a thread, on half the machine: the game is being played meanwhile.
            Parallel.For(i0, i1, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, System.Environment.ProcessorCount / 2) }, i =>
            {
                var row = rows[i - i0] = new();
                for (int j = j0; j < j1; j++)
                {
                    var p = new P2((i + Hash(i, j, kind.Salt)) * spacing, (j + Hash(i, j, kind.Salt + 1)) * spacing);
                    double away = near.DistanceAt(p);
                    if (away >= detail.Reach) continue;
                    // Thick in places and thin in others, as plants and scree are; thinning to nothing at the reach's end.
                    float patches = Noise(p.X / 26, p.Z / 26, kind.Salt) * 0.65f + Noise(p.X / 7, p.Z / 7, kind.Salt + 1) * 0.35f;
                    float keep = kind.Keep * (0.3f + 1.4f * Mathf.SmoothStep(0.35f, 0.7f, patches)) * (1 - Mathf.SmoothStep(0.6f, 1f, (float)(away / detail.Reach)));
                    float pick = Hash(i, j, kind.Salt + 2);
                    if (pick >= keep) continue;
                    if (within != null && !within.Any(b => b.Contains(p))) continue;
                    if (ground.LieAt(p) != kind.On || ground.IsNearPlayArea(p, kind.Clear)) continue;
                    if (holes.Any(h => h.Tee.DistanceTo(p) <= teeGrass)) continue;
                    if (TeeGround.IsNear(pads, p, TeeGround.ScatterClearance)) continue;
                    if (trees.Contains(((int)Math.Floor(p.X), (int)Math.Floor(p.Z)))) continue;
                    if (OnBuilding(p)) continue;
                    row.Add((p, i, j, pick / keep));
                }
            });
            var found = rows.SelectMany(r => r).ToList();

            // Too many for the frame rate: the same ones go every time, evenly from everywhere.
            float share = Math.Min(1f, detail.Most / (float)Math.Max(found.Count, 1));
            foreach (var (p, i, j, pick) in found)
            {
                if (pick >= share) continue;
                float r1 = Hash(i, j, kind.Salt + 3), r2 = Hash(i, j, kind.Salt + 4), r3 = Hash(i, j, kind.Salt + 5), yaw = Hash(i, j, kind.Salt + 6) * Mathf.Tau;
                float y = TerrainGround.MeshHeightAt(terrain, p);
                Model model;
                Vector3 scale;
                Color color;
                if (kind == Rocks)
                {
                    // Mostly small: a few big ones among a scatter of stones.
                    float width = Mathf.Lerp(kind.Smallest, kind.Largest, r1 * r1);
                    model = width < 0.2f ? Model.Pebble : r2 < 0.5f ? Model.Rock : Model.Boulder;
                    scale = new Vector3(width * (0.8f + 0.4f * r2), width * (0.7f + 0.7f * r3), width * (1.2f - 0.4f * r2));
                    color = C(desertA).Lerp(C(desertB), r2) * (0.6f + 0.5f * r3);
                    float gray = color.Luminance;
                    color = color.Lerp(new Color(gray, gray, gray), 0.3f);
                }
                else if (kind == Brush)
                {
                    // Tall, open creosote, and low gray mounds of sage between them.
                    bool low = r2 < 0.4f;
                    model = low ? Model.Sage : Model.Creosote;
                    float height = Mathf.Lerp(kind.Smallest, kind.Largest, r1) * (low ? 0.55f : 1);
                    scale = new Vector3(height * (0.85f + 0.3f * r3), height, height * (1.15f - 0.3f * r3));
                    color = low ? sage.Lerp(sageDark, r3) : olive.Lerp(oliveDark, r3);
                    y -= 0.02f;
                }
                else
                {
                    model = Model.Tuft;
                    float height = Mathf.Lerp(kind.Smallest, kind.Largest, r1);
                    float width = height * (kind == Wiregrass ? 1.2f : 1.8f);
                    scale = new Vector3(width, height, width);
                    color = kind == Wiregrass ? wire.Lerp(wireDry, r2) : straw.Lerp(strawDark, r2);
                    color *= 0.85f + 0.3f * r3;
                    y -= 0.02f;
                }

                var at = Scenery.ToGodot(p, y);
                var key = ((int)Math.Floor(at.X / ChunkSize), (int)Math.Floor(at.Z / ChunkSize), model);
                if (!chunks.TryGetValue(key, out var buffer)) chunks[key] = buffer = new List<float>();
                float cos = Mathf.Cos(yaw), sin = Mathf.Sin(yaw);
                color = color.SrgbToLinear();
                buffer.AddRange(
                [
                    cos * scale.X, 0, sin * scale.Z, at.X,
                    0, scale.Y, 0, at.Y,
                    -sin * scale.X, 0, cos * scale.Z, at.Z,
                    color.R, color.G, color.B, 1,
                ]);
            }
        }
        return chunks;
    }

    private static bool Wanted(Lie lie, Hole hole) => lie == Lie.Desert
        ? hole.Native == NativeGround.Desert || hole.NativeAreas.Any(a => a.Kind == NativeGround.Desert)
        : hole.NativeAreas.Any(a => a.Kind == NativeGround.Sand);

    /// <summary>
    /// How far each part of the course is from the nearest hole's line from tee to pin, on a coarse grid: asked a
    /// million times, of a few hundred pieces of line.
    /// </summary>
    private sealed class NearGrid
    {
        private readonly float[] _distance;
        private readonly int _countX, _countZ;

        /// <summary>The part of the course within reach of a hole.</summary>
        public Bounds Box { get; }

        public NearGrid(IReadOnlyList<Hole> holes, Bounds area, double reach)
        {
            var lines = holes.Select(h => h.Route is { Count: > 1 } route ? route : [h.Tee, h.TeeAim, h.Pin]).ToList();
            var all = Bounds.Of(lines.SelectMany(l => l)).Expand(reach);
            Box = new Bounds(new P2(Math.Max(all.Min.X, area.Min.X), Math.Max(all.Min.Z, area.Min.Z)), new P2(Math.Min(all.Max.X, area.Max.X), Math.Min(all.Max.Z, area.Max.Z)));
            _countX = Math.Max(1, (int)Math.Ceiling((Box.Max.X - Box.Min.X) / NearCell));
            _countZ = Math.Max(1, (int)Math.Ceiling((Box.Max.Z - Box.Min.Z) / NearCell));
            _distance = new float[_countX * _countZ];
            for (int i = 0; i < _countX; i++)
                for (int j = 0; j < _countZ; j++)
                {
                    var p = new P2(Box.Min.X + (i + 0.5) * NearCell, Box.Min.Z + (j + 0.5) * NearCell);
                    double best = double.MaxValue;
                    foreach (var line in lines)
                        for (int k = 0; k + 1 < line.Count; k++)
                            best = Math.Min(best, ToSegment(p, line[k], line[k + 1]));
                    _distance[i * _countZ + j] = (float)best;
                }
        }

        /// <summary>Distance from a hole's line at a point of <see cref="Box"/>.</summary>
        public double DistanceAt(P2 p)
        {
            int i = Math.Clamp((int)((p.X - Box.Min.X) / NearCell), 0, _countX - 1), j = Math.Clamp((int)((p.Z - Box.Min.Z) / NearCell), 0, _countZ - 1);
            return Box.Contains(p) ? _distance[i * _countZ + j] : double.MaxValue;
        }
    }

    private static double ToSegment(P2 p, P2 a, P2 b)
    {
        var ab = b - a;
        double len2 = ab.X * ab.X + ab.Z * ab.Z;
        double t = len2 == 0 ? 0 : Math.Clamp(((p.X - a.X) * ab.X + (p.Z - a.Z) * ab.Z) / len2, 0, 1);
        return p.DistanceTo(a + ab * t);
    }

    private static List<Shape> Quick(IReadOnlyList<Shape> shapes) => shapes.Select(Quick).ToList();

    private static Shape Quick(Shape shape) => shape switch { Polygon polygon => new SortedPolygon(polygon), Strip strip => new SortedStrip(strip), _ => shape };

    /// <summary>
    /// The edges of a shape sorted into squares, so the nearest to a point is looked for only in the squares round it.
    /// That finds it when it is within a square's side, which is further than any lie asks (the grass around a
    /// fairway, <see cref="Hole.NativeFrom"/>, is the furthest); beyond that the answer is only "far".
    /// </summary>
    private sealed class Edges
    {
        private readonly double _side;
        private readonly Dictionary<(int, int), List<(P2 A, P2 B)>> _squares = new();

        public Edges(double side = 32) => _side = side;

        public void Add(P2 a, P2 b)
        {
            for (int x = Square(Math.Min(a.X, b.X)); x <= Square(Math.Max(a.X, b.X)); x++)
                for (int z = Square(Math.Min(a.Z, b.Z)); z <= Square(Math.Max(a.Z, b.Z)); z++)
                {
                    if (!_squares.TryGetValue((x, z), out var edges)) _squares[(x, z)] = edges = new();
                    edges.Add((a, b));
                }
        }

        /// <summary>Distance to the nearest edge, or <see cref="double.MaxValue"/> if none is within a square's side.</summary>
        public double Nearest(P2 p)
        {
            double best = double.MaxValue;
            int x = Square(p.X), z = Square(p.Z);
            for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                    if (_squares.TryGetValue((x + dx, z + dz), out var edges))
                        foreach (var (a, b) in edges) best = Math.Min(best, ToSegment(p, a, b));
            return best > _side ? double.MaxValue : best;
        }

        private int Square(double v) => (int)Math.Floor(v / _side);
    }

    /// <summary>A path or a creek (<see cref="Strip"/>) that looks only at the pieces of it near a point: a wash can cross the whole course.</summary>
    private sealed record SortedStrip : Shape
    {
        private readonly Strip _of;
        private readonly Edges _edges;

        public SortedStrip(Strip of)
        {
            _of = of;
            _edges = new Edges(Math.Max(32, of.Width));
            for (int i = 0; i + 1 < of.Points.Count; i++) _edges.Add(of.Points[i], of.Points[i + 1]);
        }

        public override Bounds Box => _of.Box;
        public override bool Contains(P2 p) => DistanceTo(p) <= 0;
        public override double DistanceTo(P2 p) => _edges.Nearest(p) is var d && d < double.MaxValue ? d - _of.Width / 2 : d;
    }

    /// <summary>
    /// A polygon that answers without walking its whole outline (a mapped rough runs to thousands of points). For
    /// <see cref="Contains"/> its edges are sorted into strips along Z: only those in a point's strip can lie between
    /// it and the edge of the map, so it is <see cref="Polygon.Contains"/>'s test and answer.
    /// </summary>
    private sealed record SortedPolygon : Shape
    {
        private readonly Polygon _of;
        private readonly int[][] _strips;
        private readonly double _width;
        private readonly Edges _edges = new();

        public SortedPolygon(Polygon of)
        {
            _of = of;
            var points = of.Points;
            int count = Math.Clamp(points.Count / 4, 1, 512);
            _width = Math.Max((of.Box.Max.Z - of.Box.Min.Z) / count, 1e-9);
            var strips = new List<int>[count];
            for (int k = 0; k < count; k++) strips[k] = new List<int>();
            for (int i = 0, j = points.Count - 1; i < points.Count; j = i++)
            {
                double low = Math.Min(points[i].Z, points[j].Z), high = Math.Max(points[i].Z, points[j].Z);
                for (int k = StripOf(low, count); k <= StripOf(high, count); k++) strips[k].Add(i);
            }
            _strips = strips.Select(s => s.ToArray()).ToArray();
            // (Its islands' edges are edges of it too.)
            foreach (var ring in of.Holes.Select(h => h.Points).Prepend(points))
                for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++) _edges.Add(ring[j], ring[i]);
        }

        private int StripOf(double z, int count) => Math.Clamp((int)((z - _of.Box.Min.Z) / _width), 0, count - 1);

        public override Bounds Box => _of.Box;

        public override bool Contains(P2 p)
        {
            if (!_of.Box.Contains(p)) return false;
            var points = _of.Points;
            bool inside = false;
            foreach (int i in _strips[StripOf(p.Z, _strips.Length)])
            {
                P2 a = points[i], b = points[i == 0 ? points.Count - 1 : i - 1];
                if ((a.Z > p.Z) != (b.Z > p.Z) && p.X < (b.X - a.X) * (p.Z - a.Z) / (b.Z - a.Z) + a.X) inside = !inside;
            }
            if (!inside) return false;
            foreach (var hole in _of.Holes) if (hole.Contains(p)) return false;
            return true;
        }

        public override double DistanceTo(P2 p)
        {
            double edge = _edges.Nearest(p);
            return Contains(p) ? -Math.Min(edge, 32) : edge;
        }
    }

    /// <summary>A number from 0 to 1 that is always the same for a cell and a salt, and unlike its neighbors'.</summary>
    private static float Hash(int x, int z, int salt)
    {
        unchecked
        {
            uint h = (uint)x * 374761393u + (uint)z * 668265263u + (uint)salt * 2246822519u;
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / 16777216f;
        }
    }

    /// <summary>Smooth noise from 0 to 1 that changes over about one unit.</summary>
    private static float Noise(double x, double z, int salt)
    {
        int i = (int)Math.Floor(x), j = (int)Math.Floor(z);
        float tx = (float)(x - i), tz = (float)(z - j);
        tx = tx * tx * (3 - 2 * tx);
        tz = tz * tz * (3 - 2 * tz);
        return Mathf.Lerp(Mathf.Lerp(Hash(i, j, salt), Hash(i + 1, j, salt), tx), Mathf.Lerp(Hash(i, j + 1, salt), Hash(i + 1, j + 1, salt), tx), tz);
    }

    // ---- what they look like -----------------------------------------------------------------------

    /// <summary>
    /// A lump of flat faces, as triangles with their fronts outward: a ball (20 faces, or 80 with
    /// <paramref name="detail"/> 1) with its corners pushed in and out, stretched to <paramref name="size"/> across,
    /// and cut off flat at <paramref name="floor"/> (the faces of the cut left out: it is underground).
    /// </summary>
    private static List<(Vector3 A, Vector3 B, Vector3 C)> Lump(Random rng, int detail, Vector3 size, float floor)
    {
        float t = (1 + Mathf.Sqrt(5)) / 2;
        var corners = new List<Vector3>
        {
            new(-1, t, 0), new(1, t, 0), new(-1, -t, 0), new(1, -t, 0), new(0, -1, t), new(0, 1, t),
            new(0, -1, -t), new(0, 1, -t), new(t, 0, -1), new(t, 0, 1), new(-t, 0, -1), new(-t, 0, 1),
        };
        var faces = new List<(int A, int B, int C)>
        {
            (0, 11, 5), (0, 5, 1), (0, 1, 7), (0, 7, 10), (0, 10, 11), (1, 5, 9), (5, 11, 4), (11, 10, 2), (10, 7, 6), (7, 1, 8),
            (3, 9, 4), (3, 4, 2), (3, 2, 6), (3, 6, 8), (3, 8, 9), (4, 9, 5), (2, 4, 11), (6, 2, 10), (8, 6, 7), (9, 8, 1),
        };
        for (int pass = 0; pass < detail; pass++)
        {
            var middles = new Dictionary<(int, int), int>();
            int Middle(int a, int b)
            {
                var key = a < b ? (a, b) : (b, a);
                if (!middles.TryGetValue(key, out int m))
                {
                    middles[key] = m = corners.Count;
                    corners.Add((corners[a] + corners[b]) / 2);
                }
                return m;
            }
            var finer = new List<(int, int, int)>();
            foreach (var (a, b, c) in faces)
            {
                int ab = Middle(a, b), bc = Middle(b, c), ca = Middle(c, a);
                finer.AddRange([(a, ab, ca), (b, bc, ab), (c, ca, bc), (ab, bc, ca)]);
            }
            faces = finer;
        }
        for (int k = 0; k < corners.Count; k++)
        {
            var v = corners[k].Normalized() * (0.5f * (0.72f + 0.42f * (float)rng.NextDouble())) * size;
            corners[k] = new Vector3(v.X, Mathf.Max(v.Y, floor), v.Z);
        }
        var triangles = new List<(Vector3, Vector3, Vector3)>();
        foreach (var (a, b, c) in faces)
        {
            Vector3 pa = corners[a], pb = corners[b], pc = corners[c];
            if (pa.Y <= floor && pb.Y <= floor && pc.Y <= floor) continue;
            // (Seen from outside, Godot's front faces are clockwise.)
            triangles.Add((pb - pa).Cross(pc - pa).Dot(pa + pb + pc) < 0 ? (pa, pb, pc) : (pa, pc, pb));
        }
        return triangles;
    }

    /// <summary>
    /// A stone about 1 unit across, a third of that showing above the ground it is sunk into. UV.y is 0 at the
    /// ground and 1 from a little way up it.
    /// </summary>
    private static ArrayMesh BuildRock(int seed, int detail)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        foreach (var (a, b, c) in Lump(new Random(seed), detail, new Vector3(1, 0.62f, 0.8f), -0.1f))
        {
            var normal = (c - a).Cross(b - a).Normalized();
            foreach (var p in new[] { a, b, c })
            {
                st.SetNormal(normal);
                st.SetUV(new Vector2(0, Mathf.Clamp(p.Y / 0.22f, 0, 1)));
                st.AddVertex(p);
            }
        }
        return st.Commit();
    }

    /// <summary>
    /// A shrub 1 unit tall: a lump that is the body of it, and thin stems fanning out of that from one root with
    /// small leaves scattered round the outer part of each (single triangles, turned every way) and a leaf standing
    /// out of each face of the body, which break up its outline. Creosote stands up (<paramref name="lowest"/> stem
    /// well above the ground, in degrees) and is mostly stems; sage lies low and is mostly body
    /// (<paramref name="body"/>: how much of the shrub's width and height the lump fills, and
    /// <paramref name="detail"/> how many faces it has, as <see cref="Lump"/>). UV.y runs from 0 at the ground to 1
    /// at the top, less on the body, so it is the darker inside.
    /// </summary>
    private static ArrayMesh BuildBrush(int seed, int stems, int leaves, float lowest, float leaf, float body, int detail)
    {
        var rng = new Random(seed);
        float R() => (float)rng.NextDouble();
        Vector3 Any() => new Vector3(R() - 0.5f, R() - 0.5f, R() - 0.5f).Normalized();
        var verts = new List<(Vector3 At, Vector3 Normal, float Dark)>();
        void Triangle(Vector3 a, Vector3 b, Vector3 c, float dark = 1)
        {
            var normal = (c - a).Cross(b - a).Normalized();
            verts.Add((a, normal, dark)); verts.Add((b, normal, dark)); verts.Add((c, normal, dark));
        }
        float reach = 0;
        for (int s = 0; s < stems; s++)
        {
            // Evenly round the root, and unevenly in everything else.
            float turn = (s + R() * 0.8f) / stems * Mathf.Tau;
            float rise = Mathf.DegToRad(Mathf.Lerp(lowest, 85, R())), length = 0.7f + 0.3f * R();
            var outward = new Vector3(Mathf.Cos(turn), 0, Mathf.Sin(turn));
            var dir = outward * Mathf.Cos(rise) + Vector3.Up * Mathf.Sin(rise);
            // (Bowing outward as it goes up, as a stem does under its own weight.)
            Vector3 Spine(float t) => outward * 0.04f + (dir * t + outward * (0.22f * t * t * Mathf.Cos(rise))) * length;
            var across = dir.Cross(Vector3.Up).Normalized() * 0.012f;
            Triangle(Spine(0) - across, Spine(1), Spine(0) + across);
            reach = Mathf.Max(reach, new Vector2(Spine(1).X, Spine(1).Z).Length());
            for (int k = 0; k < leaves; k++)
            {
                float t = Mathf.Lerp(0.45f, 1, (k + R()) / leaves);
                var at = Spine(t) + Any() * (0.07f * R());
                Vector3 along = (dir + Any() * 0.9f).Normalized() * leaf * (0.7f + 0.6f * R()), side = along.Cross(Any()).Normalized() * leaf * 0.45f;
                Triangle(at - side, at + along, at + side);
            }
        }
        float top = verts.Max(v => v.At.Y);
        foreach (var (a, b, c) in Lump(rng, detail, new Vector3(2 * reach, 2 * top, 2 * reach) * body, 0))
        {
            Triangle(a, b, c, 0.6f);
            Vector3 middle = (a + b + c) / 3, outward = ((c - a).Cross(b - a).Normalized() + Any() * 0.6f + Vector3.Up * 0.3f).Normalized();
            var side = outward.Cross(Any()).Normalized() * leaf * 0.45f;
            Triangle(middle - side, middle + outward * leaf * (0.8f + 0.6f * R()), middle + side);
        }
        top = verts.Max(v => v.At.Y);
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        foreach (var (at, normal, dark) in verts)
        {
            st.SetNormal(normal);
            st.SetUV(new Vector2(0, Mathf.Clamp(at.Y / top, 0, 1) * dark));
            st.AddVertex(at / top);
        }
        return st.Commit();
    }
}
