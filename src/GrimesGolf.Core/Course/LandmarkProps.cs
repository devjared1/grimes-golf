using System.Text.Json;

namespace GrimesGolf.Core.Course;

/// <summary>The props there are. Anything else in a course's list is left out (it may be one a later version draws).</summary>
public enum PropKind { Grandstand, Tent, Leaderboard, TvTower, RopeLine, Lighthouse, Windmill, CoveredBridge }

/// <summary>
/// A prop placed on the course: its middle, and the course heading it faces (radians, 0 = +X = north, as
/// <see cref="CourseProps.TeeFurniture.Facing"/>). Its own axes are <c>forward</c> (the way it faces) and
/// <c>right</c>; everything about its size and shape is in those, in world units, from its middle, upward from
/// <see cref="PropShapes.Footing"/>'s base.
/// </summary>
public sealed record PlacedProp(PropKind Kind, P2 At, double Facing, int Seats, bool Crowd, string? Style = null, double? Height = null)
{
    /// <summary>Painted white all over, in place of the usual red and white bands (a lighthouse's <c>"style": "white"</c>).</summary>
    public bool White => Style is "white" or "plain";

    public P2 Forward => new(Math.Cos(Facing), Math.Sin(Facing));
    public P2 Right => new(-Math.Sin(Facing), Math.Cos(Facing));
    /// <summary>A point given in the prop's own axes.</summary>
    public P2 Point(double fwd, double right) => At + Forward * fwd + Right * right;
    /// <summary>A course point in the prop's own axes.</summary>
    public (double Fwd, double Right) Local(P2 p)
    {
        var d = p - At;
        return (d.X * Forward.X + d.Z * Forward.Z, d.X * Right.X + d.Z * Right.Z);
    }
}

/// <summary>
/// Something solid of a prop, in its own axes: a box (<see cref="Radius"/> 0) <see cref="HalfFwd"/> by
/// <see cref="HalfRight"/> round (<see cref="Fwd"/>, <see cref="Right"/>), or an upright cylinder there of
/// <see cref="Radius"/>; from <see cref="Bottom"/> to <see cref="Top"/> above the prop's base.
/// </summary>
public readonly record struct PropSolid(double Fwd, double Right, double HalfFwd, double HalfRight, double Bottom, double Top, double Radius = 0)
{
    /// <summary>Down into the ground, whatever the slope.</summary>
    public const double Grounded = -60;
}

/// <summary>
/// The sizes and solid shapes of the props, shared by the scenery (which builds them, in <c>PropLibrary</c>) and
/// <see cref="PropField"/> (which flies balls into them), so a ball meets a prop where it is seen to be. Like a tree's
/// <see cref="TreeShape"/>, each shape is a simplification of the drawing: a grandstand is a flight of solid steps,
/// a tower a box, a lighthouse a cylinder. Rope lines, a windmill's sails and the crowd are scenery only.
/// </summary>
public static class PropShapes
{
    // ---- grandstands ----------------------------------------------------------------------------------------

    /// <summary>A seat's width along its row, a row's depth, how much higher each row is than the one in front, and the front row's floor (wu).</summary>
    public const double SeatWidth = 0.55, RowDepth = 0.85, Rise = 0.42, Deck = 0.55;
    /// <summary>The bench's top above its row's floor, and a walkway behind the top row (wu).</summary>
    public const double SeatHeight = 0.44, BackWalk = 0.5;
    /// <summary>The sizes a grandstand comes in, and what one with no size given seats.</summary>
    public const int Small = 100, Medium = 400, Large = 1000, DefaultSeats = Medium;

    /// <summary>Rows and seats in each for a grandstand of about <paramref name="seats"/>: wide and shallow, as they're built beside a green.</summary>
    public static (int Rows, int PerRow) Seating(int seats)
    {
        seats = Math.Clamp(seats, 20, 3000);
        int rows = Math.Clamp((int)Math.Round(Math.Sqrt(seats) / 2.2, MidpointRounding.AwayFromZero), 3, 18);
        return (rows, (int)Math.Ceiling(seats / (double)rows));
    }

    /// <summary>A row's floor (wu above the base): the front row's is <see cref="Deck"/>.</summary>
    public static double RowFloor(int row) => Deck + row * Rise;

    /// <summary>Width (side to side) and depth (front to back) of a grandstand, wu.</summary>
    public static (double Width, double Depth) StandSize(int seats)
    {
        var (rows, perRow) = Seating(seats);
        return (perRow * SeatWidth + 1.2, rows * RowDepth + BackWalk);
    }

    // ---- the rest of the library -----------------------------------------------------------------------------

    public const double TentWidth = 12, TentDepth = 8, TentEave = 2.7, TentPeak = 4.6;
    public const double BoardWidth = 9, BoardDepth = 0.6, BoardBottom = 1.2, BoardTop = 5.6;
    public const double TowerSide = 3, TowerHeight = 12, TowerHut = 2.6;
    public const double LighthouseBase = 3.2, LighthouseTop = 2.1, LighthouseHeight = 18, LanternHeight = 2.4;
    /// <summary>The lantern's dome above the lantern (wu): the tower, lantern and dome make a lighthouse's quoted height.</summary>
    public const double LanternRoof = 0.75;
    /// <summary>The lowest and highest a lighthouse's whole height may be set (wu).</summary>
    public const double LighthouseLowest = 8, LighthouseHighest = 80;

    /// <summary>
    /// A lighthouse's tower, from its base to the gallery under the lantern (wu): <see cref="LighthouseHeight"/>
    /// unless the prop's <see cref="PlacedProp.Height"/> gives the whole height, base to the top of the dome, as a
    /// lighthouse's height is published.
    /// </summary>
    public static double LighthouseTower(PlacedProp p) => p.Kind == PropKind.Lighthouse && p.Height is { } whole
        ? Math.Clamp(whole, LighthouseLowest, LighthouseHighest) - LanternHeight - LanternRoof
        : LighthouseHeight;
    public const double MillBase = 4.2, MillTop = 2.7, MillHeight = 11, SailLength = 9.5;
    public const double BridgeLength = 18, BridgeWidth = 5, BridgeWall = 3.6, BridgePeak = 5.4, BridgeDeck = 0.6;
    /// <summary>A rope line's stakes are this far apart, and those standing behind it this far apart along it (wu).</summary>
    public const double StakeEvery = 3, StandEvery = 0.75;

    /// <summary>How long a rope line is: room for the people along it, or 30 wu.</summary>
    public static double RopeLength(PlacedProp p) => p.Seats > 0 ? Math.Max(6, p.Seats * StandEvery) : 30;

    /// <summary>Half its depth (along <c>forward</c>) and half its width (along <c>right</c>), wu.</summary>
    public static (double HalfFwd, double HalfRight) Footprint(PlacedProp p)
    {
        switch (p.Kind)
        {
            case PropKind.Grandstand:
                var (width, depth) = StandSize(p.Seats);
                return (depth / 2, width / 2);
            case PropKind.Tent: return (TentDepth / 2, TentWidth / 2);
            case PropKind.Leaderboard: return (1.2, BoardWidth / 2);
            case PropKind.TvTower: return (TowerSide / 2, TowerSide / 2);
            case PropKind.RopeLine: return (0.2, RopeLength(p) / 2);
            case PropKind.Lighthouse: return (LighthouseBase, LighthouseBase);
            case PropKind.Windmill: return (MillBase, MillBase);
            case PropKind.CoveredBridge: return (BridgeLength / 2, BridgeWidth / 2);
            default: return (1, 1);
        }
    }

    /// <summary>
    /// The level a prop is built from (its floor), and the lowest ground under it (its footings go down to that).
    /// Built level at the highest ground under it, so nothing hangs in the air on a slope; a covered bridge is level
    /// with the higher of its two banks.
    /// </summary>
    public static (double Base, double Low) Footing(PlacedProp p, Func<P2, double> groundAt)
    {
        var (hf, hr) = Footprint(p);
        var at = p.Kind == PropKind.CoveredBridge
            ? new[] { p.Point(hf, 0), p.Point(-hf, 0) }
            : new[] { p.At, p.Point(hf, hr), p.Point(hf, -hr), p.Point(-hf, hr), p.Point(-hf, -hr), p.Point(hf, 0), p.Point(-hf, 0), p.Point(0, hr), p.Point(0, -hr) };
        var heights = at.Select(groundAt).ToList();
        double low = p.Kind == PropKind.CoveredBridge ? Math.Min(heights.Min(), groundAt(p.At)) : heights.Min();
        return (heights.Max(), low);
    }

    /// <summary>The solid parts of a prop, in its own axes (none for a rope line).</summary>
    public static IReadOnlyList<PropSolid> Solids(PlacedProp p)
    {
        const double down = PropSolid.Grounded;
        switch (p.Kind)
        {
            case PropKind.Grandstand:
            {
                // A step for each row, from its front edge to the back, as high as its benches.
                var (rows, _) = Seating(p.Seats);
                var (width, depth) = StandSize(p.Seats);
                var steps = new List<PropSolid>();
                for (int r = 0; r < rows; r++)
                {
                    double front = depth / 2 - r * RowDepth;
                    steps.Add(new PropSolid((front + -depth / 2) / 2, 0, (front + depth / 2) / 2, width / 2, down, RowFloor(r) + SeatHeight));
                }
                return steps;
            }
            case PropKind.Tent: return [new PropSolid(0, 0, TentDepth / 2, TentWidth / 2, down, (TentEave + TentPeak) / 2)];
            case PropKind.Leaderboard: return [new PropSolid(0, 0, BoardDepth / 2, BoardWidth / 2, down, BoardTop)];
            case PropKind.TvTower: return [new PropSolid(0, 0, TowerSide / 2, TowerSide / 2, down, TowerHeight + TowerHut)];
            case PropKind.Lighthouse: return [new PropSolid(0, 0, 0, 0, down, LighthouseTower(p) + LanternHeight, (LighthouseBase + LighthouseTop) / 2)];
            case PropKind.Windmill: return [new PropSolid(0, 0, 0, 0, down, MillHeight + 1.5, (MillBase + MillTop) / 2)];
            case PropKind.CoveredBridge:
                // Its walls and roof: a ball can be played through it, as golfers do.
                return
                [
                    new PropSolid(0, BridgeWidth / 2, BridgeLength / 2, 0.15, down, BridgeDeck + BridgeWall),
                    new PropSolid(0, -BridgeWidth / 2, BridgeLength / 2, 0.15, down, BridgeDeck + BridgeWall),
                    new PropSolid(0, 0, BridgeLength / 2, BridgeWidth / 2 + 0.3, BridgeDeck + BridgeWall, BridgeDeck + BridgePeak),
                ];
            default: return [];
        }
    }

    /// <summary>Where a crowd's sound comes from: the middle of the people, a little above their heads.</summary>
    public static P2 CrowdAt(PlacedProp p) => p.Kind == PropKind.RopeLine ? p.Point(-1.5, 0) : p.At;
}

/// <summary>
/// The props of a course a ball can hit, shaped as <see cref="PropShapes.Solids"/> says. Whatever part is met
/// throws the ball back off its face, as a tree's trunk does (<see cref="TreeField"/> carries this and asks it at each
/// step of a shot's path); a ball coming down on top of one (a roof, the stands) bounces about in it.
/// </summary>
public sealed class PropField
{
    /// <summary>A prop this close to where the ball was played from isn't in the way (the player stands clear of it).</summary>
    private const double ClearOfStart = 1.0;

    private readonly record struct Solid(PlacedProp Prop, PropSolid Shape, double Base, double Reach);
    private readonly List<Solid> _solids = new();

    public PropField(IEnumerable<PlacedProp> props, Terrain? terrain)
    {
        foreach (var p in props)
        {
            double floor = PropShapes.Footing(p, q => terrain?.HeightAt(q) ?? 0).Base;
            foreach (var s in PropShapes.Solids(p))
            {
                double reach = Math.Sqrt(s.Fwd * s.Fwd + s.Right * s.Right) + Math.Max(s.Radius, Math.Sqrt(s.HalfFwd * s.HalfFwd + s.HalfRight * s.HalfRight));
                _solids.Add(new Solid(p, s, floor, reach));
            }
        }
    }

    public bool IsEmpty => _solids.Count == 0;

    /// <summary>
    /// Whether the point (<paramref name="flat"/> on the course, <paramref name="y"/> high) is inside a prop. If it
    /// is, <paramref name="away"/> is the way out of the face it went in by (a unit, across the ground) or, when it
    /// came down on top, zero. <paramref name="start"/> is where the shot was played from.
    /// </summary>
    public bool Meets(P2 flat, double y, P2 start, out P2 away) => Meets(flat, y, start, out away, out _);

    /// <summary>As <see cref="Meets(P2, double, P2, out P2)"/>, saying which prop was met.</summary>
    public bool Meets(P2 flat, double y, P2 start, out P2 away, out PlacedProp? prop)
    {
        away = default;
        prop = null;
        foreach (var s in _solids)
        {
            if (flat.DistanceTo(s.Prop.At) > s.Reach) continue;
            double up = y - s.Base;
            if (up < s.Shape.Bottom || up > s.Shape.Top) continue;
            if (Inside(s, start, ClearOfStart)) continue;
            if (!Inside(s, flat, 0)) continue;
            prop = s.Prop;
            var (f, r) = s.Prop.Local(flat);
            double df = f - s.Shape.Fwd, dr = r - s.Shape.Right;
            double fromTop = s.Shape.Top - up;
            if (s.Shape.Radius > 0)
            {
                double across = Math.Sqrt(df * df + dr * dr);
                if (fromTop < s.Shape.Radius - across) return true;
                var o = s.Prop.Forward * (df / Math.Max(across, 1e-6)) + s.Prop.Right * (dr / Math.Max(across, 1e-6));
                away = o;
                return true;
            }
            // Out by the face it is nearest (the top included).
            double outFwd = s.Shape.HalfFwd - Math.Abs(df), outRight = s.Shape.HalfRight - Math.Abs(dr);
            if (fromTop <= outFwd && fromTop <= outRight) return true;
            away = outFwd < outRight ? s.Prop.Forward * Math.Sign(df == 0 ? 1 : df) : s.Prop.Right * Math.Sign(dr == 0 ? 1 : dr);
            return true;
        }
        return false;
    }

    /// <summary>
    /// Whether a ball on the ground at <paramref name="p"/> would be inside a prop (within <paramref name="margin"/>
    /// of one standing on the ground), where it can't be seen or played from: it's dropped clear (<see cref="HoleRound"/>).
    /// </summary>
    public bool Covers(P2 p, double margin = 0) => Covering(p, margin) != null;

    /// <summary>The prop a ball on the ground at <paramref name="p"/> would be inside (see <see cref="Covers"/>), or null.</summary>
    public PlacedProp? Covering(P2 p, double margin = 0)
    {
        foreach (var s in _solids)
            if (s.Shape.Bottom <= 0 && p.DistanceTo(s.Prop.At) <= s.Reach + margin && Inside(s, p, margin)) return s.Prop;
        return null;
    }

    /// <summary>What a prop is called in a shot's message ("Off the grandstand").</summary>
    public static string Name(PropKind kind) => kind switch
    {
        PropKind.TvTower => "TV tower",
        PropKind.CoveredBridge => "covered bridge",
        PropKind.RopeLine => "rope line",
        _ => kind.ToString().ToLowerInvariant(),
    };

    private static bool Inside(in Solid s, P2 p, double margin)
    {
        var (f, r) = s.Prop.Local(p);
        double df = f - s.Shape.Fwd, dr = r - s.Shape.Right;
        return s.Shape.Radius > 0
            ? df * df + dr * dr <= Sq(s.Shape.Radius + margin)
            : Math.Abs(df) <= s.Shape.HalfFwd + margin && Math.Abs(dr) <= s.Shape.HalfRight + margin;
    }

    private static double Sq(double v) => v * v;
}

/// <summary>Reads a course's <c>props</c> and places them on it.</summary>
public static class LandmarkProps
{
    /// <summary>
    /// The props in a landmarks file written as JSON (the <c>props</c> list of <c>tools/landmarks/&lt;id&gt;.json</c>,
    /// read by <see cref="CourseLandmarks.Parse"/>); none if it can't be read.
    /// </summary>
    public static IReadOnlyList<LandmarkProp> Parse(string? json, GeoFrame frame) => CourseLandmarks.Parse(json, frame).Props;

    /// <summary>The kind a prop's name means, or null for one this version doesn't know ("tv-tower", "tv tower" and "tvtower" are the same).</summary>
    public static PropKind? KindOf(string name)
    {
        string key = new string(name.Where(char.IsLetter).ToArray()).ToLowerInvariant();
        foreach (var k in Enum.GetValues<PropKind>())
            if (k.ToString().ToLowerInvariant() == key) return k;
        return key switch { "stand" or "bleachers" or "grandstandsmall" or "grandstandlarge" => PropKind.Grandstand, "hospitalitytent" or "marquee" => PropKind.Tent, "rope" or "ropes" => PropKind.RopeLine, _ => null };
    }

    /// <summary>The props on the course, in its own frame. Kinds this version doesn't know are left out.</summary>
    public static IReadOnlyList<PlacedProp> Place(IEnumerable<LandmarkProp> props)
    {
        var placed = new List<PlacedProp>();
        foreach (var p in props)
        {
            if (KindOf(p.Kind) is not { } kind) continue;
            string size = p.Kind.ToLowerInvariant();
            int seats = p.Seats ?? (kind != PropKind.Grandstand ? 0
                : size.EndsWith("small") ? PropShapes.Small : size.EndsWith("large") ? PropShapes.Large : PropShapes.DefaultSeats);
            // (A compass bearing and a course heading are the same angle: 0 is north, +X, and 90 east, +Z.)
            placed.Add(new PlacedProp(kind, p.At, p.Facing * Math.PI / 180, seats, p.Crowd, p.Style, kind == PropKind.Lighthouse ? p.Height : null));
        }
        return placed;
    }

    /// <summary>
    /// A course's props in its own frame, each moved back from the tees where it stood too near one
    /// (<see cref="TeeGround.PropClearance"/>; rope lines may line a tee, as they do at a tournament).
    /// </summary>
    public static IReadOnlyList<PlacedProp> Of(Course course) =>
        course.Landmarks.Props.Count > 0 ? ClearOfTees(Place(course.Landmarks.Props), course.TeePads) : [];

    /// <summary>The props, each moved straight back from the nearest tee pad until its footprint is <see cref="TeeGround.PropClearance"/> from all of them.</summary>
    public static IReadOnlyList<PlacedProp> ClearOfTees(IReadOnlyList<PlacedProp> props, IReadOnlyList<Shape> pads)
    {
        if (pads.Count == 0) return props;
        return props.Select(p =>
        {
            if (p.Kind == PropKind.RopeLine) return p;
            var (f, r) = PropShapes.Footprint(p);
            var at = TeeGround.PushedClear(pads, p.At, Math.Sqrt(f * f + r * r), TeeGround.PropClearance);
            return at == p.At ? p : p with { At = at };
        }).ToList();
    }
}
