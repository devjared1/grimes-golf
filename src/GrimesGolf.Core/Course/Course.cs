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
        init { _holes = value; _standing = null; _obstacles = null; }
    }

    /// <summary>The tees the holes are played from (<see cref="TeeBoxes.Play(Course, TeeColor)"/>).</summary>
    public TeeColor Tees { get; init; }

    public bool SharedLayout { get; init; }

    /// <summary>
    /// The 18-hole courses the map this came from holds, by name ("Holes 1-18", "Holes 19-36"), where its holes make
    /// more than one: <see cref="OsmCourse.Load"/> plays any one of them. Empty for a map of one course.
    /// </summary>
    public IReadOnlyList<string> Layouts { get; init; } = Array.Empty<string>();

    /// <summary>The part of the world the course is in, for how it looks (<see cref="Regions"/>).</summary>
    public Region Region { get; init; }

    /// <summary>Area covered by the course (shared layouts), for the ground and scenery.</summary>
    public Bounds Extent { get; init; }

    /// <summary>
    /// Footprints of the buildings mapped in and around the course (the clubhouse, a cart barn). Scenery only: a ball
    /// flies through them, and they're no part of the course's fingerprint.
    /// </summary>
    public IReadOnlyList<Polygon> Buildings { get; init; } = Array.Empty<Polygon>();

    /// <summary>The course's own scenery: its stone bridges and beds of azaleas. Scenery only, like <see cref="Buildings"/>.</summary>
    public CourseLandmarks Landmarks
    {
        get => _landmarks;
        init { _landmarks = value; _obstacles = null; }   // (L2: its props are obstacles)
    }
    private readonly CourseLandmarks _landmarks = CourseLandmarks.None;

    /// <summary>Areas mapped as woods (shared layouts); trees are planted there.</summary>
    public IReadOnlyList<Shape> Woods { get; init; } = Array.Empty<Shape>();

    /// <summary>
    /// The real trees, if they were surveyed (shared layouts): every tree in and around the course. Null = not
    /// surveyed; the scenery plants its own.
    /// </summary>
    public IReadOnlyList<CourseTree>? Trees { get; init; }

    private TreeField? _obstacles;
    private IReadOnlyList<CourseTree>? _standing;

    /// <summary>
    /// The surveyed trees that stand on the course: all but those near a tee or just behind it, which are cleared
    /// so the camera there has a view. These are the trees drawn, and the only ones a ball can hit.
    /// </summary>
    public IReadOnlyList<CourseTree>? StandingTrees =>
        Trees == null ? null : _standing ??= Trees.Where(t => !Holes.Any(h => ClearedAroundTee(h, t.At))).ToList();

    /// <summary>
    /// The standing trees as things a ball can hit (no trees when they weren't surveyed: planted scenery isn't in
    /// play), and the course's solid props; null when there's neither.
    /// </summary>
    public TreeField? Obstacles
    {
        get
        {
            if (_obstacles != null) return _obstacles;
            // L2 (props): grandstands and the like are in play too, surveyed trees or not.
            var props = LandmarkProps.Of(this);
            var solid = props.Count > 0 ? new PropField(props, Terrain) : null;
            if (StandingTrees is not { } trees && solid is not { IsEmpty: false }) return null;
            return _obstacles = new TreeField(StandingTrees ?? [], Terrain) { Props = solid is { IsEmpty: false } ? solid : null };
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
    /// its value is null if the course has none). Not used by play, and not part of <see cref="CourseFingerprint"/>.
    /// </summary>
    public Lazy<Horizon?>? Horizon { get; init; }

    /// <summary>Set for a practice green (<see cref="PracticeGreen"/>): there's no tee, out-of-bounds line or yardage to draw.</summary>
    public PracticeKind? Practice { get; init; }

    /// <summary>Attribution to show for the map data, if any.</summary>
    public string? Credit { get; init; }

    /// <summary>Problems found while importing (and how they were handled).</summary>
    public IReadOnlyList<string> Notes { get; init; } = Array.Empty<string>();
}
