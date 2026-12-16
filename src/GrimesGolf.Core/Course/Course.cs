namespace GrimesGolf.Core.Course;

/// <summary>
/// A set of holes to play. With <see cref="SharedLayout"/> the holes are parts of one mapped course: they share one
/// coordinate frame and the same feature lists, so the whole course is drawn once and neighboring holes are in play.
/// Otherwise each hole is drawn on its own (the test holes all start at the origin).
/// </summary>
public sealed record Course(string Name, IReadOnlyList<Hole> Holes)
{
    private readonly IReadOnlyList<Hole> _holes = Holes;

    /// <summary>The holes. (A copy with other holes works out its own standing trees: they depend on where the tees are.)</summary>
    public IReadOnlyList<Hole> Holes
    {
        get => _holes;
        init { _holes = value; _standing = null; _obstacles = null; _named = null; _padsFound = null; _solidBuildings = null; }
    }

    private readonly IReadOnlyList<Shape>? _pads;
    private IReadOnlyList<Shape>? _padsFound;

    /// <summary>
    /// The ground every tee stands on (<see cref="TeeGround.Pads"/>): built level, and kept clear of trees, props and
    /// the sea. A mapped course has them from its holes as mapped (<see cref="OsmCourse"/>), so they stay the same
    /// whichever tees it's played from; otherwise they're found from the holes.
    /// </summary>
    public IReadOnlyList<Shape> TeePads
    {
        get => _pads ?? (_padsFound ??= TeeGround.Pads(Holes));
        init { _pads = value; _standing = null; _obstacles = null; _named = null; }
    }

    /// <summary>The tees the holes are played from (<see cref="TeeBoxes.Play(Course, TeeColor)"/>).</summary>
    public TeeColor Tees { get; init; }

    public bool SharedLayout
    {
        get => _shared;
        init { _shared = value; _solidBuildings = null; _obstacles = null; }
    }

    private readonly bool _shared;

    /// <summary>
    /// The 18-hole courses the map this came from holds, by name ("Holes 1-18", "Holes 19-36"), where its holes make
    /// more than one: <see cref="OsmCourse.Load"/> plays any one of them. Empty for a map of one course.
    /// </summary>
    public IReadOnlyList<string> Layouts { get; init; } = Array.Empty<string>();

    private readonly Region _region;

    /// <summary>The part of the world the course is in, for how it looks (<see cref="Regions"/>), and for its palms (<see cref="TreeShape.FormOf"/>, <see cref="Understory"/>).</summary>
    public Region Region
    {
        get => _region;
        init { _region = value; _standing = null; _obstacles = null; _named = null; }
    }

    /// <summary>Area covered by the course (shared layouts), for the ground and scenery.</summary>
    public Bounds Extent { get; init; }

    /// <summary>
    /// The buildings in and around the course (the clubhouse, a cart barn, the houses along a fairway): those its map
    /// has, and those in its <c>buildings.json</c> (<see cref="BuildingSurvey"/>), with their heights where they were
    /// measured. Those that stand (<see cref="SolidBuildings"/>) are in play: a ball comes off them. No surveyed tree
    /// stands inside one (<see cref="StandingTrees"/>).
    /// </summary>
    public IReadOnlyList<CourseBuilding> Buildings
    {
        get => _buildings;
        init { _buildings = value; _solidBuildings = null; _standing = null; _obstacles = null; _named = null; }
    }

    private readonly IReadOnlyList<CourseBuilding> _buildings = Array.Empty<CourseBuilding>();
    private IReadOnlyList<CourseBuilding>? _solidBuildings;

    /// <summary>
    /// The buildings that stand on a mapped course (shared layouts): all but one mapped out over the water (a boathouse,
    /// a dock), which would stand on the pond's bed. These are the ones drawn, and a ball comes off them
    /// (<see cref="Obstacles"/>); they're in the fingerprint (<see cref="CourseFingerprint"/>).
    /// </summary>
    public IReadOnlyList<CourseBuilding> SolidBuildings => _solidBuildings ??= !SharedLayout || Holes.Count == 0 || _buildings.Count == 0 ? []
        : _buildings.Where(b => !Holes[0].Water.Any(w => w.Box.Contains(b.Footprint.Centroid) && w.Contains(b.Footprint.Centroid))).ToList();

    private readonly CourseLandmarks _landmarks = CourseLandmarks.None;

    /// <summary>
    /// The course's own scenery: its stone bridges, flower beds, named trees and props. Scenery only but for its trees
    /// (named trees, stands and clear rings change <see cref="StandingTrees"/>) and its solid props (<see cref="Obstacles"/>).
    /// </summary>
    public CourseLandmarks Landmarks
    {
        get => _landmarks;
        init { _landmarks = value; _standing = null; _obstacles = null; _named = null; }
    }

    /// <summary>Areas mapped as woods (shared layouts); trees are planted there.</summary>
    public IReadOnlyList<Shape> Woods { get; init; } = Array.Empty<Shape>();

    /// <summary>
    /// The real trees, if they were surveyed (shared layouts): every tree in and around the course. Null = not
    /// surveyed; the scenery plants its own.
    /// </summary>
    public IReadOnlyList<CourseTree>? Trees
    {
        get => _trees;
        init { _trees = value; _standing = null; _obstacles = null; _named = null; }
    }

    private readonly IReadOnlyList<CourseTree>? _trees;

    private TreeField? _obstacles;
    private IReadOnlyList<CourseTree>? _standing, _named;
    private bool _changedAtLoad;

    /// <summary>
    /// The surveyed trees that stand on the course: all but those near a tee or just behind it, which are cleared
    /// so the camera there has a view, those too near any tee box (<see cref="TooNearTee"/>), those in the sea or
    /// at its very edge (<see cref="InSea"/>), and those under a roof (<see cref="UnderRoof"/>: the lidar took the
    /// building or the grandstand for a tree), with the palms the survey couldn't see under the canopy added
    /// (<see cref="Understory"/>), and the course's landmarks in (<see cref="CourseLandmarks.Plant"/>: named trees
    /// and stands added, clear rings taken out; a stand plants nothing too near a tee either, but a named tree stays
    /// where it was put). These are the trees drawn, and the only ones a ball can hit.
    /// </summary>
    public IReadOnlyList<CourseTree>? StandingTrees => Trees == null ? null : _standing ??= FindStanding();

    /// <summary>
    /// Whether the trees that stand differ from the survey by more than the tees and the sea make them (trees taken
    /// from under a roof, or palms added under the canopy): their places are then hashed into the fingerprint.
    /// </summary>
    public bool TreesChangedAtLoad
    {
        get { _ = StandingTrees; return _changedAtLoad; }
    }

    private List<CourseTree> FindStanding()
    {
        bool open(P2 p) => !Holes.Any(h => ClearedAroundTee(h, p)) && !InSea(p);
        var surveyed = Trees!.Where(t => open(t.At) && !TooNearTee(t)).ToList();
        var roofs = new Roofs(Buildings, LandmarkProps.Of(this));
        var standing = surveyed.Where(t => !roofs.Cover(t.At, t.Crown)).ToList();
        var hole = Holes.FirstOrDefault();
        var palms = Understory.Palms(standing, Region, p => open(p) && !roofs.Cover(p, Understory.Crown)
                && (hole == null || hole.LieAt(p) is not (Lie.Tee or Lie.Fairway or Lie.Fringe or Lie.Green or Lie.Bunker or Lie.Water or Lie.CartPath)))
            .Where(t => !TooNearTee(t)).ToList();
        _changedAtLoad = standing.Count < surveyed.Count || palms.Count > 0;
        return ClearOfTees(Landmarks.Plant(standing.Concat(palms), hole));
    }

    /// <summary>
    /// Whether a surveyed tree at <paramref name="p"/> stands under a roof: its trunk inside a building's footprint, or
    /// inside a prop's (a grandstand, a tent, a tower; not a rope line) or within half its crown of one, at most 3 wu.
    /// The lidar takes roofs and stands for trees where the survey has no buildings classified, and a crown drawn
    /// through a grandstand's seats looks wrong whatever measured it.
    /// </summary>
    public bool UnderRoof(P2 p, double crown = 0) => new Roofs(Buildings, LandmarkProps.Of(this)).Cover(p, crown);

    /// <summary>The footprints of the buildings and props, in buckets so a course's trees are checked against them quickly.</summary>
    private sealed class Roofs
    {
        private const double Bucket = 40, PropReach = 3;
        private readonly Dictionary<(long, long), List<Polygon>> _buildings = new();
        private readonly List<PlacedProp> _props;

        public Roofs(IReadOnlyList<CourseBuilding> buildings, IReadOnlyList<PlacedProp> props)
        {
            foreach (var b in buildings)
            {
                var box = b.Footprint.Box;
                for (long i = Key(box.Min.X); i <= Key(box.Max.X); i++)
                    for (long j = Key(box.Min.Z); j <= Key(box.Max.Z); j++)
                    {
                        if (!_buildings.TryGetValue((i, j), out var list)) _buildings[(i, j)] = list = new List<Polygon>();
                        list.Add(b.Footprint);
                    }
            }
            _props = props.Where(p => p.Kind != PropKind.RopeLine).ToList();
        }

        private static long Key(double v) => (long)Math.Floor(v / Bucket);

        public bool Cover(P2 p, double crown)
        {
            if (_buildings.TryGetValue((Key(p.X), Key(p.Z)), out var list) && list.Any(f => f.Box.Contains(p) && f.Contains(p))) return true;
            double margin = Math.Min(crown / 2, PropReach);
            foreach (var prop in _props)
            {
                var (hf, hr) = PropShapes.Footprint(prop);
                if (p.DistanceTo(prop.At) > Math.Sqrt(hf * hf + hr * hr) + margin) continue;
                var (f, r) = prop.Local(p);
                if (Math.Abs(f) <= hf + margin && Math.Abs(r) <= hr + margin) return true;
            }
            return false;
        }
    }

    /// <summary>
    /// Whether a point is in the sea the course plays (<see cref="Hole.Sea"/>) or within <paramref name="margin"/> of its
    /// water (<see cref="SeaSheet.TreeMargin"/> unless given): no surveyed tree stands there (a tree drawn in the water would be one a ball hits in the water),
    /// nor does the scenery plant one. Named trees are put where they are meant to be, and stay.
    /// </summary>
    public bool InSea(P2 p, double margin = SeaSheet.TreeMargin) => Holes.Count > 0 && Holes[0].Sea is { } sea && sea.IsNear(p, margin);

    /// <summary>Whether a tree stands too near a tee box: its trunk within <see cref="TeeGround.TreeClearance"/> of one, or its crown within a couple of wu.</summary>
    public bool TooNearTee(CourseTree t) => TeeGround.IsNear(TeePads, t.At, Math.Max(TeeGround.TreeClearance, t.Crown + 2));

    /// <summary>The trees less those a stand planted too near a tee (<see cref="TooNearTee"/>); the named trees are all kept.</summary>
    private List<CourseTree> ClearOfTees(IEnumerable<CourseTree> trees)
    {
        var named = Landmarks.Trees.Select(t => t.At).ToHashSet();
        return trees.Where(t => t.Species == null || named.Contains(t.At) || !TooNearTee(t)).ToList();
    }

    /// <summary>
    /// The trees the landmarks name (<see cref="CourseTree.Species"/> set: named trees and stands), surveyed course or
    /// not. Drawn as their species; on a course without a survey they are its only trees in play.
    /// </summary>
    public IReadOnlyList<CourseTree> NamedTrees => _named ??= (StandingTrees ?? (Landmarks.ChangesTrees ? ClearOfTees(Landmarks.Plant(null, Holes.FirstOrDefault())) : []))
        .Where(t => t.Species != null).ToList();

    /// <summary>
    /// The standing trees as things a ball can hit (no surveyed trees when there was no survey: planted scenery isn't
    /// in play, but the trees the landmarks name are), the course's solid props and its buildings; null when there's
    /// none of these.
    /// </summary>
    public TreeField? Obstacles
    {
        get
        {
            if (_obstacles != null) return _obstacles;
            var trees = StandingTrees ?? (NamedTrees.Count > 0 ? NamedTrees : null);
            // L2 (props): grandstands and the like are in play too, surveyed trees or not.
            var props = LandmarkProps.Of(this);
            var solid = props.Count > 0 ? new PropField(props, Terrain) : null;
            var buildings = SolidBuildings.Count > 0 ? new BuildingField(SolidBuildings, Terrain) : null;
            if (trees == null && solid is not { IsEmpty: false } && buildings is not { IsEmpty: false }) return null;
            return _obstacles = new TreeField(trees ?? [], Terrain, Region)
            {
                Props = solid is { IsEmpty: false } ? solid : null,
                Buildings = buildings is { IsEmpty: false } ? buildings : null,
            };
        }
    }

    /// <summary>Near the tee or just behind it, where the camera sits: no surveyed tree is kept here.</summary>
    public static bool ClearedAroundTee(Hole hole, P2 p)
    {
        var d = p - hole.Tee;
        var aim = hole.TeeAim - hole.Tee;
        double yaw = Math.Atan2(aim.Z, aim.X);
        double along = d.X * Math.Cos(yaw) + d.Z * Math.Sin(yaw), side = -d.X * Math.Sin(yaw) + d.Z * Math.Cos(yaw);
        return along is > -40 and < 25 && Math.Abs(side) < 30;
    }

    /// <summary>Ground heights, if elevation data was loaded (null = flat).</summary>
    public Terrain? Terrain { get; init; }

    /// <summary>Where the course is on the earth (mapped courses), for lining scenery data up with it. Not used by play.</summary>
    public GeoFrame? Frame { get; init; }

    /// <summary>
    /// The land for kilometers around, for the scenery (read from the course's files the first time it's asked for;
    /// its value is null if the course has none). Not used by play but for its sea, which is found when the course
    /// loads and kept on each hole (<see cref="Hole.Sea"/>, in <see cref="CourseFingerprint"/>).
    /// </summary>
    public Lazy<Horizon?>? Horizon { get; init; }

    /// <summary>Set for a practice green (<see cref="PracticeGreen"/>): there's no tee, out-of-bounds line or yardage to draw.</summary>
    public PracticeKind? Practice { get; init; }

    /// <summary>Attribution to show for the map data, if any.</summary>
    public string? Credit { get; init; }

    /// <summary>
    /// What the game shows from the course's published scorecard (worked out the first time it's asked for; its value
    /// is null if the course has no card, or none that fits it). Not used by play, and no part of the fingerprint.
    /// </summary>
    public Lazy<ShownCard?>? Card { get; init; }

    /// <summary>Problems found while importing (and how they were handled).</summary>
    public IReadOnlyList<string> Notes { get; init; } = Array.Empty<string>();
}
