using GrimesGolf.Physics;

namespace GrimesGolf.Core.Course;

/// <param name="Flight">The ball's path in hole coordinates (Y = height of the ball), cut off where it actually stopped.</param>
/// <param name="Rest">Where the ball finished (the pin if holed). After a penalty or cart-path relief the next shot is from <see cref="NextBall"/>.</param>
public sealed record ShotOutcome(
    FlightResult Flight, P2 Start, P2 Rest, Lie RestLie, P2 NextBall, bool Holed, int Penalty, int Strokes, string Message)
{
    /// <summary>How the lie and stance changed the measured launch (null for putts and unplayed shots).</summary>
    public LieAdjustment? LieEffect { get; init; }
    /// <summary>The hole ended without holing out: the strokes reached the house-rules limit (double par).</summary>
    public bool PickedUp { get; init; }
    /// <summary>The hole is finished, holed or picked up.</summary>
    public bool HoleOver => Holed || PickedUp;
    /// <summary>How the lie changed the shot, as text, for an outcome received from another PC (which has no <see cref="LieEffect"/>).</summary>
    public string? LieNote { get; init; }

    /// <summary>"From the rough: −5% speed, −30% spin" when the lie or stance changed the shot (empty otherwise).</summary>
    public string LieText => LieNote ?? (LieEffect is { Changed: true, Summary: { Length: > 0 } summary } e ? $"{LieWords(e.Condition)}: {summary}" : "");

    private static string LieWords(LieCondition c)
    {
        string lie = c.Kind switch
        {
            LieKind.Rough => "From the rough", LieKind.DeepRough => "From deep rough", LieKind.Sand => "From the sand",
            LieKind.Fringe => "From the fringe", _ => "",
        };
        // A slope too slight to count as "sloping" can still nudge the launch; with no lie to name, call it the slope.
        string stance = c.IsLevel && lie.Length > 0 ? "" : "sloping lie";
        return lie.Length == 0 ? char.ToUpper(stance[0]) + stance[1..] : stance.Length == 0 ? lie : $"{lie}, {stance}";
    }
}

/// <summary>
/// Plays a round over a list of holes: positions the ball, applies each shot along an aim heading, works out where it
/// finishes and keeps score. Penalties are stroke-and-distance (one stroke, replay from the previous spot).
/// <see cref="HouseRules"/> set the tap-in distance, mulligans and the double-par pick-up.
/// <para>
/// The ball's motion comes from the physics engine (<see cref="GrimesGolf.Physics"/>): aerodynamic flight, bounces
/// and roll over the hole's ground (<see cref="CourseGround"/>: real heights with <see cref="Terrain"/>, flat
/// without; surface by lie). This class adds the rules the physics doesn't know: water and out of bounds stop the
/// ball, a ball rolling in a bunker can't roll out of it, a ball stopping on a cart path gets free relief, and the cup
/// can catch it.
/// </para>
/// </summary>
public sealed class HoleRound
{
    /// <summary>
    /// The ball meets the cup if its center passes within <see cref="CaptureRadius"/> of the pin (cup radius plus
    /// ball radius). Dead center it drops at up to <see cref="CaptureSpeed"/> wu/s; nearer the edge it has to be
    /// slower, otherwise it lips out (rides the rim and turns away) or, if it's fast and well centered, skips over.
    /// </summary>
    public const double CaptureRadius = 0.075, CaptureSpeed = 1.6;
    /// <summary>Regulation cup: 4.25 in across, at least 4 in deep.</summary>
    public const double CupRadius = 0.054, CupDepth = 0.10;

    /// <summary>Gravity along a slope for a rolling ball (solid sphere: 5/7 g), for the putt read's first guess.</summary>
    private const double SlopeGravity = 5.0 / 7.0 * PhysicsConstants.Gravity;
    private const double RecordEvery = 0.02;

    /// <summary>Trees a ball can hit (null = none in play).</summary>
    public TreeField? Trees { get; set; }

    /// <summary>What's left of a ball's speed after a branch (a range) or a trunk, and of its forward speed when it lands from one.</summary>
    private const double BranchKeepsMin = 0.1, BranchKeepsMax = 0.35, TrunkKeeps = 0.4, LandingKeeps = 0.4;

    private static readonly GolfPhysicsEngine Engine = new();

    private readonly int?[] _scores;
    private (P2 Ball, int Hole, double Heading, double Speed, int Physics)? _read;
    /// <summary>The round before the last counted shot on this hole, for a mulligan.</summary>
    private State? _beforeLast;

    public HoleRound(IReadOnlyList<Hole> holes, Terrain? terrain = null, HouseRules? rules = null)
    {
        Holes = holes;
        Terrain = terrain;
        Rules = rules ?? HouseRules.Strict;
        AutoPutt = Rules.AutoPutt;
        MulligansLeft = Rules.Mulligans;
        _scores = new int?[holes.Count];
        StartHole(0);
    }

    public IReadOnlyList<Hole> Holes { get; }
    /// <summary>Ground heights (null = flat).</summary>
    public Terrain? Terrain { get; }
    public HouseRules Rules { get; }
    /// <summary>
    /// This player doesn't putt: once their ball is on the green the game putts it out (<see cref="AutoPutter"/>), and
    /// the gimme circle isn't used. On for everyone with the house rule; on for one player when their launch monitor
    /// can't read putts (a Garmin R10), which is how players who putt and players who can't share a round.
    /// </summary>
    public bool AutoPutt { get; set; }
    public IReadOnlyList<int?> Scores => _scores;
    public int HoleIndex { get; private set; }
    public Hole Hole => Holes[HoleIndex];
    public P2 Ball { get; private set; }
    public Lie Lie { get; private set; }
    public int Strokes { get; private set; }
    /// <summary>The hole is finished (holed out, or picked up at the house-rules limit).</summary>
    public bool Holed { get; private set; }
    /// <summary>The hole was picked up at double par rather than holed.</summary>
    public bool PickedUp { get; private set; }
    public int MulligansLeft { get; private set; }
    /// <summary>A mulligan can take back the last shot: one is left, and the hole wasn't holed by it.</summary>
    public bool CanMulligan => MulligansLeft > 0 && _beforeLast != null && (!Holed || PickedUp);
    /// <summary>The first hole this player plays (0, unless they joined the round part-way through).</summary>
    public int FirstHole { get; private set; }
    public bool RoundComplete => _scores.Skip(FirstHole).All(s => s != null);
    public double DistanceToPin => Ball.DistanceTo(Hole.Pin);
    /// <summary>
    /// The wind on this hole for full shots (calm: the physics tuning's wind, if any). Putts roll in still air, as
    /// their read assumes.
    /// </summary>
    public CourseWind Wind { get; set; } = CourseWind.Calm;

    public void StartHole(int index)
    {
        HoleIndex = index;
        Ball = Hole.Tee;
        Lie = Lie.Tee;
        Strokes = 0;
        Holed = false;
        PickedUp = false;
        _beforeLast = null;
        _scores[index] = null;
    }

    /// <summary>
    /// Practice: puts the ball down at <paramref name="at"/> as a fresh attempt at this hole: no strokes, not holed, and
    /// the lie whatever the ground is there (never the tee, which a practice green doesn't have).
    /// </summary>
    public void Place(P2 at)
    {
        Ball = at;
        Lie = Hole.LieAt(at);
        Strokes = 0;
        Holed = false;
        PickedUp = false;
        _beforeLast = null;
        _scores[HoleIndex] = null;
    }

    /// <summary>Where the round stands (hole, ball, lie, strokes, that hole's score), to replay a shot from.</summary>
    public sealed record State(int HoleIndex, P2 Ball, Lie Lie, int Strokes, bool Holed, int? Score, bool PickedUp = false);

    public State Save() => new(HoleIndex, Ball, Lie, Strokes, Holed, _scores[HoleIndex], PickedUp);

    /// <summary>Puts the round back to <paramref name="s"/>, e.g. to replay the shot played from there.</summary>
    public void Restore(State s)
    {
        HoleIndex = s.HoleIndex;
        Ball = s.Ball;
        Lie = s.Lie;
        Strokes = s.Strokes;
        Holed = s.Holed;
        PickedUp = s.PickedUp;
        _beforeLast = null;
        _scores[s.HoleIndex] = s.Score;
    }

    /// <summary>
    /// Takes a saved round back up (after a restart): every hole's score, where the current hole stands and the
    /// mulligans left. Scores for holes outside this course are ignored.
    /// </summary>
    public void Resume(IReadOnlyList<int?> scores, State current, int mulligansLeft, int firstHole = 0)
    {
        for (int i = 0; i < _scores.Length; i++) _scores[i] = i < scores.Count ? scores[i] : null;
        Restore(current);
        MulligansLeft = Math.Clamp(mulligansLeft, 0, Rules.Mulligans);
        FirstHole = Math.Clamp(firstHole, 0, _scores.Length - 1);
    }

    /// <summary>The round before the last counted shot on this hole (what a mulligan goes back to), null if none.</summary>
    public State? BeforeLast => _beforeLast;

    /// <summary>
    /// Sets the round to exactly this, mulligan state included (unlike <see cref="Resume"/>, nothing is clamped or
    /// forgotten): for an online snapshot, so every PC's round is the host's.
    /// </summary>
    public void Load(IReadOnlyList<int?> scores, State current, int mulligansLeft, int firstHole, State? beforeLast)
    {
        for (int i = 0; i < _scores.Length; i++) _scores[i] = i < scores.Count ? scores[i] : null;
        Restore(current);
        MulligansLeft = Math.Max(0, mulligansLeft);
        FirstHole = Math.Clamp(firstHole, 0, _scores.Length - 1);
        _beforeLast = beforeLast;
    }

    /// <summary>
    /// Ends the hole without holing out (a player skipped online after dropping): it scores <paramref name="score"/>
    /// and can't be taken back. Nothing happens if the hole is already finished.
    /// </summary>
    public void PickUpHole(int score)
    {
        if (Holed) return;
        Strokes = Math.Max(Strokes, score);
        Holed = PickedUp = true;
        _scores[HoleIndex] = Strokes;
        _beforeLast = null;
    }

    /// <summary>What a skipped player scores on the hole: double par, or the strokes already taken if more.</summary>
    public int SkipScore => Math.Max(Strokes, 2 * Hole.Par);

    /// <summary>A player joining part-way through: they start on the tee of hole <paramref name="index"/>; the holes before don't count for them.</summary>
    public void JoinAt(int index)
    {
        FirstHole = index;
        StartHole(index);
    }

    /// <summary>Takes back the last shot (stroke, penalty and all) and uses up one mulligan. False if none can be taken.</summary>
    public bool Mulligan()
    {
        if (!CanMulligan) return false;
        var before = _beforeLast!;
        Restore(before);
        MulligansLeft--;
        return true;
    }

    public double GroundAt(P2 p) => Terrain?.HeightAt(p) ?? 0;
    private CourseGround Ground => new(Hole, Terrain);

    /// <summary>
    /// Heading (radians, 0 = +X, positive = right) for the next shot: at the tee aim point on the first stroke, at the
    /// pin after that, and on the green where the putt read says (allowing for break).
    /// </summary>
    public double DefaultAimHeading() => Lie == Lie.Green && !Holed ? ReadPutt().Heading : Heading(Ball, DefaultTarget);

    /// <summary>The default target: where the tee shot is aimed on the first stroke, the pin after that.</summary>
    public P2 DefaultTarget => Strokes == 0 ? Hole.TeeAim : Hole.Pin;

    /// <summary>
    /// Distance the shot to <paramref name="target"/> plays: its length plus the rise (uphill plays longer, downhill
    /// shorter; a world unit of height is roughly a world unit of carry), then longer into the wind and shorter with it.
    /// </summary>
    public double PlaysLike(P2 target)
    {
        double d = Ball.DistanceTo(target) + (GroundAt(target) - GroundAt(Ball));
        return Wind.IsCalm ? d : d * Wind.PlaysLikeFactor(Heading(Ball, target));
    }

    public static double Heading(P2 from, P2 to) => Math.Atan2(to.Z - from.Z, to.X - from.X);

    /// <summary>
    /// Approximate deceleration (wu/s²) of a ball rolling on flat ground of this lie: the engine surface's rolling
    /// resistance (green ≈ stimp 10). Air drag adds a little on top. Used to pace putts.
    /// </summary>
    public static double RollDecel(Lie lie) => CourseGround.SurfaceFor(lie).RollingResistance * PhysicsConstants.Gravity;

    /// <summary>
    /// The ball's lie at <paramref name="at"/> for a shot along <paramref name="headingRad"/>: the surface, and the
    /// stance slope from the ground (uphill along the aim; ball above or below the feet, which depends on which side
    /// of the ball the golfer stands: a right-hander stands to its left). Tees are built level (and the ball is
    /// teed up), so tee shots are always level whatever the elevation data says.
    /// </summary>
    public LieCondition StanceAt(P2 at, double headingRad, bool leftHanded)
    {
        var kind = CourseGround.ToLieKind(Hole.LieAt(at));
        if (Terrain == null || kind == LieKind.Tee) return new LieCondition(kind, LeftHanded: leftHanded);
        var g = Terrain.Gradient(at);
        double c = Math.Cos(headingRad), s = Math.Sin(headingRad);
        double alongRise = g.X * c + g.Z * s, rightRise = -g.X * s + g.Z * c;
        const double toDeg = 180 / Math.PI;
        return new LieCondition(kind, Math.Atan(alongRise) * toDeg, Math.Atan(leftHanded ? -rightRise : rightRise) * toDeg, leftHanded);
    }

    /// <summary>Loft for the lie model: the club preset's, else a guess from the launch angle.</summary>
    private static double LoftFor(string? club, RangeShot shot) => ClubPresets.Find(club)?.LoftDeg ?? Math.Clamp(shot.LaunchDeg * 1.6, 8, 64);

    /// <summary>
    /// Plays one shot. <paramref name="putt"/> rolls the ball along the ground instead of flying it. Full shots are
    /// adjusted for the lie and stance (<see cref="LieModel"/>; <paramref name="club"/> gives the loft for sidehill
    /// lies). A shot the engine can't simulate (impossible launch numbers) isn't counted and leaves the ball where it was.
    /// </summary>
    public ShotOutcome Play(RangeShot shot, bool putt, double headingRad, string? club = null, bool leftHanded = false)
    {
        if (Holed) throw new InvalidOperationException("The hole is finished.");
        // Already on the green and not putting (a scramble's pick, a round carried on): whatever was hit, the game putts out.
        if (AutoPutt && Lie == Lie.Green) return PuttOut(shot, headingRad);

        var start = Ball;
        var path = new List<FlightPoint>();
        int landing = 0;
        double carryYd = 0, apexYd = 0, hang = 0, descent = 0;
        (P2 Stop, Lie Lie, bool Holed) end;
        LieAdjustment? lieEffect = null;
        int? treeHit = null;
        PropKind? propHit = null;
        bool buildingHit = false;

        try
        {
            if (putt)
            {
                double dir = headingRad + shot.DirectionDeg * Math.PI / 180;
                end = RollFrom(path, start, new P2(Math.Cos(dir), Math.Sin(dir)) * (shot.BallMph / Units.WorldSpeedToMph), 0, cup: true);
                // A putt (from off the green, say) meets a trunk or a grandstand as any rolling ball does.
                var random = ShotRandom(shot, start, headingRad);
                if (Trees?.FirstContact(path, start, random) is { } tree)
                {
                    treeHit = tree.Index + 1;
                    propHit = tree.Prop;
                    buildingHit = tree.Building != null;
                    end = OffTheTree(path, tree, random, ref landing, ref carryYd, ref apexYd, ref hang, ref descent);
                }
            }
            else
            {
                var measured = LaunchConditions.FromDisplayUnits(shot.BallMph, shot.LaunchDeg, shot.DirectionDeg, Math.Max(0, shot.SpinRpm), shot.SpinAxisDeg);
                lieEffect = ActivePhysics.LieModel.Apply(measured, StanceAt(start, headingRad, leftHanded), LoftFor(club, shot));
                var rules = new HoleRules(Hole, cup: true);
                var r = Engine.SimulateShot(new SimulationRequest
                {
                    Launch = lieEffect.Launch,
                    Terrain = Ground,
                    Ball = ActivePhysics.Ball,
                    Environment = Wind.IsCalm ? ActivePhysics.Environment : ActivePhysics.Environment with { Wind = Wind.Field() },
                    Options = SimulationOptions.Default with
                    {
                        StartX = start.Z, StartY = start.X, AimHeadingDegrees = headingRad * 180 / Math.PI,
                        TrajectorySampleIntervalSeconds = RecordEvery, Observer = rules,
                    },
                });
                path.AddRange(r.Trajectory.Select(p => CourseGround.ToFlightPoint(p)));
                landing = r.LandingIndex;
                carryYd = r.CarryYards;
                apexYd = r.ApexYards;
                hang = r.TimeOfFlight;
                descent = r.LandingAngleDegrees;
                var random = ShotRandom(shot, start, headingRad);
                if (Trees?.FirstContact(path, start, random) is { } tree)
                {
                    treeHit = tree.Index + 1;
                    propHit = tree.Prop;
                    buildingHit = tree.Building != null;
                    end = OffTheTree(path, tree, random, ref landing, ref carryYd, ref apexYd, ref hang, ref descent);
                }
                else end = Finish(path, rules.Event, CourseGround.ToCourse(r.FinalPosition), cup: true);
            }
        }
        catch (SimulationValidationException e)
        {
            var still = new FlightResult(new[] { OnGround(start, 0), OnGround(start, 0) }, 0, 0, 0, 0, 0, 0, 0);
            return new ShotOutcome(still, start, start, Lie, Ball, false, 0, Strokes, "Shot not played: " + string.Join(" ", e.Problems));
        }

        var (rest, restLie, holed) = end;
        _beforeLast = Save();
        int penalty = restLie is Lie.Water or Lie.OutOfBounds ? 1 : 0;
        Strokes += 1 + penalty;
        int? max = Rules.MaxScore(Hole.Par);
        bool pickedUp = false;
        (P2 At, Lie Lie)? relief = null;
        string message;
        if (holed)
        {
            message = Strokes == 1 ? "Hole in one!" : $"Holed! {ScoreName(Strokes, Hole.Par)}";
        }
        else if (penalty > 0)
        {
            message = restLie == Lie.Water ? "In the water. 1 stroke penalty, replay from the previous spot."
                                           : "Out of bounds. 1 stroke penalty, replay from the previous spot.";
        }
        else if (restLie == Lie.Green && AutoPutt)
        {
            // This player doesn't putt: the game putts out from where it finished (beyond double par it's picked up below).
            var auto = AutoPuttFrom(rest, path.Count > 0 ? path[^1].T : 0, ShotRandom(shot, start, headingRad));
            if (max is { } most && Strokes + auto.Putts > most) { Strokes = most; message = ""; }
            else
            {
                Strokes += auto.Putts;
                holed = true;
                path.AddRange(auto.Path);
                message = $"{auto.Text}. {ScoreName(Strokes, Hole.Par)}";
            }
        }
        else if (restLie == Lie.Green && rest.DistanceTo(Hole.Pin) <= Rules.GimmeUnits && Strokes + 1 <= (max ?? int.MaxValue))
        {
            Strokes++;
            holed = true;
            message = $"Tapped in. {ScoreName(Strokes, Hole.Par)}";
        }
        else if (Trees?.Props?.Covering(rest) is { } inside && ObstacleRelief(rest) is { } clear)
        {
            // Come down on top of a grandstand, or inside a tent: dropped beside it, free (an immovable obstruction).
            relief = clear;
            message = $"Free relief from the {PropField.Name(inside.Kind)}: {LieName(clear.Lie).ToLowerInvariant()}, {clear.At.DistanceTo(Hole.Pin) * Units.WorldToYards:0} yd to the pin";
        }
        else if (Trees?.Buildings?.Covers(rest) == true && ObstacleRelief(rest) is { } off)
        {
            // Come to rest on a roof (in bounds): dropped beside the building, free, as from any immovable obstruction.
            relief = off;
            message = $"Free relief from the building: {LieName(off.Lie).ToLowerInvariant()}, {off.At.DistanceTo(Hole.Pin) * Units.WorldToYards:0} yd to the pin";
        }
        else if (restLie == Lie.CartPath && CartPathRelief(rest) is { } drop)
        {
            relief = drop;
            message = $"Cart path: free relief to the {LieName(drop.Lie).ToLowerInvariant()}, {drop.At.DistanceTo(Hole.Pin) * Units.WorldToYards:0} yd to the pin";
        }
        else message = $"{LieName(restLie)}, {rest.DistanceTo(Hole.Pin) * Units.WorldToYards:0} yd to the pin";

        if (!holed && Strokes >= max)
        {
            // House rules: that's the most a hole can cost. Pick up and score double par.
            pickedUp = true;
            Strokes = max.Value;
            message = (penalty > 0 ? message.Split('.')[0] + ". " : "") + (restLie == Lie.Green && AutoPutt ? "On the green. " : "")
                    + $"Picked up: double par, {Strokes}.";
        }

        if (holed) { Holed = true; Ball = Hole.Pin; Lie = Lie.Green; _scores[HoleIndex] = Strokes; }
        else
        {
            if (penalty == 0) { Ball = relief?.At ?? rest; Lie = relief?.Lie ?? restLie; }
            if (pickedUp) { Holed = PickedUp = true; _scores[HoleIndex] = Strokes; }
        }

        if (treeHit != null) message = (buildingHit ? "Off a building. " : propHit is { } kind ? $"Off the {PropField.Name(kind)}. " : "Off a tree. ") + message;
        var flight = new FlightResult(path, landing, carryYd, start.DistanceTo(rest) * Units.WorldToYards, apexYd,
            Offline(start, rest, headingRad) * Units.WorldToYards, hang, descent) { TreeHitIndex = treeHit, PropHit = propHit != null || buildingHit };
        return new ShotOutcome(flight, start, rest, restLie, Ball, holed, penalty, Strokes, message) { LieEffect = lieEffect, PickedUp = pickedUp };
    }

    private FlightPoint OnGround(P2 p, double t) => new(t, p.X, GroundAt(p), p.Z);

    // ---- auto-putting ------------------------------------------------------------------------

    /// <summary>The ball waits this long before each auto-putt, so each can be seen for what it is (seconds).</summary>
    private const double AutoPuttPause = 1.2;

    /// <summary>
    /// Putts out from <paramref name="from"/> for a player who doesn't putt (see <see cref="AutoPutter"/>): each putt
    /// is read, struck with a golfer's error and rolled over the green, until one drops, one is close enough to be
    /// given, or the last one allowed is given. The path (times from <paramref name="t"/>) shows every putt.
    /// </summary>
    private (int Putts, List<FlightPoint> Path, string Text) AutoPuttFrom(P2 from, double t, Random random)
    {
        var pin = Hole.Pin;
        var path = new List<FlightPoint>();
        var left = new List<double>();
        var ball = from;
        int putts = 0;
        while (true)
        {
            putts++;
            path.Add(OnGround(ball, t += AutoPuttPause));
            if (ball.DistanceTo(pin) <= AutoPutter.TapInUnits || putts >= AutoPutter.MaxPutts)
            {
                AddTapIn(path, ball, t);
                break;
            }
            var read = ReadPuttFrom(ball, Hole.LieAt(ball));
            var (heading, speed) = AutoPutter.Strike(read.Heading, Heading(ball, pin), read.Speed, random);
            int before = path.Count;
            var end = RollFrom(path, ball, new P2(Math.Cos(heading), Math.Sin(heading)) * speed, t, cup: true);
            if (end.Holed) break;
            if (end.Lie is Lie.Water or Lie.OutOfBounds or Lie.Bunker)
            {
                // Nobody auto-putts into trouble: that one is taken as a putt left where a poor one would leave it.
                path.RemoveRange(before, path.Count - before);
                end = (ball + (pin - ball) * 0.8, Lie.Green, false);
                path.Add(OnGround(end.Stop, t + 2));
            }
            t = path[^1].T;
            ball = end.Stop;
            left.Add(ball.DistanceTo(pin));
        }
        return (putts, path, AutoPutter.Describe(from.DistanceTo(pin), left, putts));
    }

    /// <summary>A putt that's given: the ball rolls gently to the hole and drops.</summary>
    private void AddTapIn(List<FlightPoint> path, P2 from, double t)
    {
        var pin = Hole.Pin;
        double d = from.DistanceTo(pin);
        if (d > CupRadius)
        {
            var edge = pin + (from - pin) * (CupRadius / d);   // the lip nearest the ball
            double seconds = 0.5 + 0.9 * (d - CupRadius);
            int steps = Math.Max(4, (int)(seconds / RecordEvery / 2));
            for (int k = 1; k <= steps; k++)
            {
                double f = (double)k / steps, eased = 1 - (1 - f) * (1 - f);   // slowing as it arrives
                path.Add(OnGround(from + (edge - from) * eased, t + seconds * f));
            }
            from = edge;
            t += seconds;
        }
        AddDrop(path, from, t);
    }

    /// <summary>
    /// The whole stroke is the game's: the ball is already on the green and this player doesn't putt. No shot is
    /// played; the putts are counted from where the ball lies.
    /// </summary>
    private ShotOutcome PuttOut(RangeShot shot, double headingRad)
    {
        var start = Ball;
        _beforeLast = Save();
        var path = new List<FlightPoint> { OnGround(start, 0) };
        var auto = AutoPuttFrom(start, 0, ShotRandom(shot, start, headingRad));
        bool pickedUp = Rules.MaxScore(Hole.Par) is { } most && Strokes + auto.Putts > most;
        string message;
        if (pickedUp)
        {
            Strokes = Rules.MaxScore(Hole.Par)!.Value;
            PickedUp = true;
            path.Add(OnGround(start, 1));
            message = $"On the green. Picked up: double par, {Strokes}.";
        }
        else
        {
            Strokes += auto.Putts;
            path.AddRange(auto.Path);
            Ball = Hole.Pin;
            message = $"{auto.Text}. {ScoreName(Strokes, Hole.Par)}";
        }
        Holed = true;
        _scores[HoleIndex] = Strokes;
        var rest = pickedUp ? start : Hole.Pin;
        var flight = new FlightResult(path, 0, 0, start.DistanceTo(rest) * Units.WorldToYards, 0, 0, 0, 0);
        return new ShotOutcome(flight, start, rest, Lie.Green, Ball, !pickedUp, 0, Strokes, message) { PickedUp = pickedUp };
    }

    /// <summary>Random numbers fixed by the shot, so a saved or replayed shot meets the same branches.</summary>
    private static Random ShotRandom(RangeShot s, P2 start, double heading)
    {
        ulong h = 14695981039346656037;
        foreach (double v in new[] { s.BallMph, s.LaunchDeg, s.DirectionDeg, s.SpinRpm, s.SpinAxisDeg, start.X, start.Z, heading })
            h = (h ^ (ulong)BitConverter.DoubleToInt64Bits(v)) * 1099511628211;
        return new Random((int)(h ^ (h >> 32)));
    }

    /// <summary>
    /// The ball met a tree: the path stops there and carries on as what's left of it. A trunk throws it back the way it
    /// came; a branch takes most of its speed and sends it off in a new direction. A building's wall or roof bounces it
    /// off as a hard face does. It falls from there (off any building it meets on the way down, and rolling down or
    /// along a roof it lands on) and rolls out, with the usual rules (hazards, the cup) applying from where it comes
    /// down; one that comes to rest on a roof stays there (it's dropped clear, or is out of bounds, as the rules say).
    /// </summary>
    private (P2 Stop, Lie Lie, bool Holed) OffTheTree(List<FlightPoint> path, in TreeContact hit, Random random,
        ref int landing, ref double carryYd, ref double apexYd, ref double hang, ref double descent)
    {
        bool stillInAir = hit.Index < landing;
        var start = new P2(path[0].X, path[0].Z);
        path.RemoveRange(hit.Index + 1, path.Count - hit.Index - 1);
        if (hit.At.T > path[^1].T) path.Add(hit.At);

        double vx = hit.VelocityX, vy = hit.VelocityY, vz = hit.VelocityZ;
        if (hit.Building is { } face)
        {
            (vx, vy, vz) = Bounce(vx, vy, vz, face);
        }
        else if (hit.Trunk)
        {
            var away = new P2(hit.At.X - hit.TreeAt.X, hit.At.Z - hit.TreeAt.Z);
            double length = Math.Max(away.Length, 1e-6);
            double nx = away.X / length, nz = away.Z / length, into = vx * nx + vz * nz;
            vx = (vx - 2 * into * nx) * TrunkKeeps;
            vz = (vz - 2 * into * nz) * TrunkKeeps;
            vy *= TrunkKeeps;
        }
        else
        {
            double speed = Math.Sqrt(vx * vx + vy * vy + vz * vz) * (BranchKeepsMin + random.NextDouble() * (BranchKeepsMax - BranchKeepsMin));
            double side = random.NextDouble() * 2 * Math.PI, up = random.NextDouble() * 1.4 - 0.9;
            double flat = Math.Sqrt(Math.Max(0, 1 - Math.Min(1, up * up)));
            vx = flat * Math.Cos(side) * speed;
            vz = flat * Math.Sin(side) * speed;
            vy = up * speed;
        }

        var buildings = Trees?.Buildings;
        double x = hit.At.X, y = hit.At.Y, z = hit.At.Z, t = hit.At.T;
        bool onRoof = false;
        for (double fallen = 0; fallen < 20; fallen += RecordEvery)
        {
            vy -= PhysicsConstants.Gravity * RecordEvery;
            double nx = x + vx * RecordEvery, ny = y + vy * RecordEvery, nz = z + vz * RecordEvery;
            t += RecordEvery;
            if (buildings != null && buildings.Meets(new P2(x, z), y, new P2(nx, nz), ny, start, out var met))
            {
                (vx, vy, vz) = Bounce(vx, vy, vz, met);
                onRoof = met.Roof;
                if (met.Roof)
                {
                    // On the roof: it goes on along it, just over it.
                    (x, z) = (nx, nz);
                    y = met.RoofY + 0.001;
                }
                // (Off a wall it stays where it was, going the other way.)
                path.Add(new FlightPoint(t, x, y, z));
                if (onRoof && Math.Sqrt(vx * vx + vy * vy + vz * vz) < RestsOnRoof) break;
                continue;
            }
            (x, y, z) = (nx, ny, nz);
            onRoof = false;
            double ground = GroundAt(new P2(x, z));
            bool down = y <= ground;
            if (down) y = ground;
            path.Add(new FlightPoint(t, x, y, z));
            if (down) break;
        }

        var at = new P2(x, z);
        if (stillInAir)
        {
            landing = path.Count - 1;
            carryYd = new P2(path[0].X, path[0].Z).DistanceTo(at) * Units.WorldToYards;
            apexYd = Math.Min(apexYd, (path.Max(p => p.Y) - path[0].Y) * Units.WorldToYards);
            hang = t;
            descent = Math.Atan2(-vy, Math.Max(new P2(vx, vz).Length, 1e-6)) * 180 / Math.PI;
        }
        // Come to rest up on a roof: it stays there.
        if (onRoof) return (at, Hole.LieAt(at), false);
        int rolled = path.Count;
        var end = RollFrom(path, at, new P2(vx, vz) * LandingKeeps, t, cup: true);
        return buildings == null ? end : AgainstTheWall(path, rolled, start, buildings) ?? end;
    }

    /// <summary>What's left of the speed into a building's face (wall or roof) after a bounce, and how much the face's grip takes off the speed along it.</summary>
    private const double WallBounce = 0.45, FaceGrip = 0.2;
    /// <summary>Slower than this (wu/s) into a face, the ball doesn't bounce but rolls along it, slowed by rolling (a share of gravity).</summary>
    private const double RollsOnFace = 1.0, FaceRoll = 0.15;
    /// <summary>A ball going slower than this on a roof (wu/s) has come to rest there.</summary>
    private const double RestsOnRoof = 0.15;

    /// <summary>
    /// The velocity off a building's face: its speed into the face turned back with <see cref="WallBounce"/> of it (a
    /// slow one not at all), and its speed along the face slowed by the face's grip (as a ball rolling on it, for a slow one).
    /// </summary>
    private static (double, double, double) Bounce(double vx, double vy, double vz, BuildingHit face)
    {
        double into = vx * face.NX + vy * face.NY + vz * face.NZ;
        if (into >= 0) return (vx, vy, vz);   // (already going away from it)
        double tx = vx - into * face.NX, ty = vy - into * face.NY, tz = vz - into * face.NZ;
        double along = Math.Sqrt(tx * tx + ty * ty + tz * tz);
        bool rolling = -into < RollsOnFace;
        double slow = rolling ? FaceRoll * PhysicsConstants.Gravity * RecordEvery : FaceGrip * (1 + WallBounce) * -into;
        double keep = along > 1e-9 ? Math.Max(0, along - slow) / along : 0;
        double back = rolling ? 0 : -into * WallBounce;
        return (tx * keep + back * face.NX, ty * keep + back * face.NY, tz * keep + back * face.NZ);
    }

    /// <summary>
    /// Where a ball rolling out (the path from <paramref name="from"/>) first runs into a building's wall: it stops
    /// against it, and the path ends there. Null if it doesn't.
    /// </summary>
    private (P2 Stop, Lie Lie, bool Holed)? AgainstTheWall(List<FlightPoint> path, int from, P2 start, BuildingField buildings)
    {
        for (int i = Math.Max(from, 1); i < path.Count; i++)
        {
            var a = path[i - 1];
            var b = path[i];
            if (!buildings.Meets(new P2(a.X, a.Z), a.Y, new P2(b.X, b.Z), b.Y, start, out _)) continue;
            path.RemoveRange(i, path.Count - i);
            var stop = new P2(a.X, a.Z);
            return (stop, Hole.LieAt(stop), false);
        }
        return null;
    }

    /// <summary>How far clear of a cart path the relief point is (the ball and the golfer's stance), m.</summary>
    public const double ReliefClearance = 0.6;
    /// <summary>Furthest the search for relief looks (wu); beyond it the ball is played from the path.</summary>
    private const double ReliefSearch = 20;

    /// <summary>
    /// Free relief from a cart path at <paramref name="at"/>: the nearest point at least <see cref="ReliefClearance"/>
    /// from every path, no nearer the hole, in bounds and on grass (not a bunker, green or water). Of equally near
    /// points, the one closest to the hole. Null if there's none within <see cref="ReliefSearch"/>.
    /// </summary>
    public (P2 At, Lie Lie)? CartPathRelief(P2 at)
    {
        var hole = Hole;
        double toPin = at.DistanceTo(hole.Pin);
        var paths = hole.CartPaths.Where(c => c.IsNear(at, ReliefSearch + ReliefClearance)).ToList();
        for (double r = 0.25; r <= ReliefSearch; r += 0.25)
        {
            (P2 At, Lie Lie)? best = null;
            double bestToPin = double.MaxValue;
            int steps = Math.Max(72, (int)Math.Ceiling(2 * Math.PI * r / 0.25));
            for (int k = 0; k < steps; k++)
            {
                double a = 2 * Math.PI * k / steps;
                var p = at + new P2(Math.Cos(a), Math.Sin(a)) * r;
                double d = p.DistanceTo(hole.Pin);
                if (d < toPin || d >= bestToPin || paths.Any(c => c.DistanceTo(p) < ReliefClearance) || Trees?.Buildings?.Covers(p, ReliefClearance) == true) continue;
                var lie = hole.LieAt(p);
                if (lie is Lie.Fairway or Lie.Rough or Lie.DeepRough or Lie.Fringe or Lie.Tee) { best = (p, lie); bestToPin = d; }
            }
            if (best != null) return best;
        }
        return null;
    }

    /// <summary>Furthest the search for relief from a prop or building looks (wu): the biggest grandstand is about 50 wu across, a clubhouse more.</summary>
    private const double PropReliefSearch = 120;

    /// <summary>
    /// Free relief from a prop or building the ball came to rest inside or on (on top of a grandstand, under a tent,
    /// on a roof): the nearest point at least <see cref="ReliefClearance"/> clear of every prop and building, no nearer
    /// the hole, in bounds and not in water. Of equally near points, the one closest to the hole. Null if there's none
    /// within <see cref="PropReliefSearch"/>.
    /// </summary>
    private (P2 At, Lie Lie)? ObstacleRelief(P2 at)
    {
        var hole = Hole;
        var props = Trees?.Props;
        var buildings = Trees?.Buildings;
        double toPin = at.DistanceTo(hole.Pin);
        for (double r = 0.5; r <= PropReliefSearch; r += 0.5)
        {
            (P2 At, Lie Lie)? best = null;
            double bestToPin = double.MaxValue;
            int steps = Math.Max(72, (int)Math.Ceiling(2 * Math.PI * r / 0.5));
            for (int k = 0; k < steps; k++)
            {
                double a = 2 * Math.PI * k / steps;
                var p = at + new P2(Math.Cos(a), Math.Sin(a)) * r;
                double d = p.DistanceTo(hole.Pin);
                if (d < toPin || d >= bestToPin || props?.Covers(p, ReliefClearance) == true || buildings?.Covers(p, ReliefClearance) == true) continue;
                var lie = hole.LieAt(p);
                if (lie is not (Lie.Water or Lie.OutOfBounds or Lie.CartPath)) { best = (p, lie); bestToPin = d; }
            }
            if (best != null) return best;
        }
        return null;
    }

    /// <summary>What stopped the ball (a rule, not the physics).</summary>
    private enum StopKind { Hazard, Bunker, LandedInCup, Cup }

    /// <summary>
    /// The hole's rules, applied at every ground impact and ground step of a simulation: water and out of bounds
    /// stop the ball; a ball rolling in a bunker can't roll out of it; a ball landing on the cup goes in; a
    /// rolling ball reaching the cup is handed to <see cref="AtTheCup"/>. One per simulation (it keeps state).
    /// </summary>
    private sealed class HoleRules : IGroundObserver
    {
        private readonly Hole _hole;
        private readonly bool _cup;
        /// <summary>Where the rolling ball last was in the sand (null: it isn't rolling in a bunker).</summary>
        private P2? _inSand;

        public HoleRules(Hole hole, bool cup) { _hole = hole; _cup = cup; }

        public (StopKind Kind, P2 At, Lie Lie, P2 Velocity)? Event { get; private set; }

        public bool ShouldStop(in BallState s, double time, GroundEventKind kind)
        {
            var p = CourseGround.ToCourse(s.Position);
            var lie = _hole.LieAt(p);
            var v = CourseGround.ToCourse(s.Velocity);
            if (lie is Lie.Water or Lie.OutOfBounds) return Stop(StopKind.Hazard, p, lie, v);
            if (kind == GroundEventKind.Impact)
            {
                _inSand = null;   // a new roll starts after the last bounce (a ball can hop out of a bunker)
                return _cup && p.DistanceTo(_hole.Pin) <= CaptureRadius && Stop(StopKind.LandedInCup, p, Lie.Green, v);
            }
            // The sand slows a rolling ball (the physics: the ball runs into it as far as its pace takes it), but it
            // can't roll out again over the lip: it stops at the bunker's edge.
            if (lie == Lie.Bunker) _inSand = p;
            else if (_inSand is { } edge) return Stop(StopKind.Bunker, edge, Lie.Bunker, v);
            return _cup && p.DistanceTo(_hole.Pin) <= CaptureRadius && Stop(StopKind.Cup, p, Lie.Green, v);
        }

        private bool Stop(StopKind kind, P2 at, Lie lie, P2 velocity)
        {
            Event = (kind, at, lie, velocity);
            return true;
        }
    }

    /// <summary>Where a simulated ball ends up once the rules are applied. <paramref name="rest"/> is where the physics left it.</summary>
    private (P2 Stop, Lie Lie, bool Holed) Finish(List<FlightPoint> path, (StopKind Kind, P2 At, Lie Lie, P2 Velocity)? ev, P2 rest, bool cup)
    {
        double t = path.Count > 0 ? path[^1].T : 0;
        if (ev is not { } e)
        {
            if (cup && rest.DistanceTo(Hole.Pin) <= CupRadius)
            {
                AddDrop(path, rest, t);   // stopped over the hole: it falls
                return (Hole.Pin, Lie.Green, true);
            }
            return (rest, Hole.LieAt(rest), false);
        }
        switch (e.Kind)
        {
            case StopKind.LandedInCup:
                AddDrop(path, e.At, t);   // straight in
                return (Hole.Pin, Lie.Green, true);
            case StopKind.Cup:
            {
                // Closest approach to the pin along the line it's rolling.
                double speed = e.Velocity.Length;
                var dir = speed > 1e-9 ? e.Velocity * (1 / speed) : new P2(1, 0);
                double ahead = Math.Max(0, (Hole.Pin.X - e.At.X) * dir.X + (Hole.Pin.Z - e.At.Z) * dir.Z);
                var near = e.At + dir * ahead;
                double tNear = t + (speed > 1e-9 ? ahead / speed : 0);
                path.Add(OnGround(near, tNear));
                return AtTheCup(path, near, dir, speed, tNear);
            }
            default:
                return (e.At, e.Lie, false);
        }
    }

    /// <summary>
    /// Rolls the ball from <paramref name="from"/> with horizontal velocity <paramref name="v"/> (wu/s) through the
    /// engine's putting simulation, appending the path (times offset by <paramref name="t"/>) and applying the rules.
    /// </summary>
    private (P2 Stop, Lie Lie, bool Holed) RollFrom(List<FlightPoint> path, P2 from, P2 v, double t, bool cup)
    {
        double speed = v.Length;
        if (speed < 1e-3)
        {
            path.Add(OnGround(from, t));
            return Finish(path, null, from, cup);
        }
        var rules = new HoleRules(Hole, cup);
        var r = Engine.SimulatePutt(new PuttingRequest
        {
            Terrain = Ground, StartX = from.Z, StartY = from.X, BallSpeed = Math.Min(speed, MaxRollSpeed),
            DirectionDegrees = Math.Atan2(v.Z, v.X) * 180 / Math.PI, TrajectorySampleIntervalSeconds = RecordEvery, Observer = rules,
            Ball = ActivePhysics.Ball, Environment = ActivePhysics.Environment,
        });
        path.AddRange(r.Trajectory.Select(p => CourseGround.ToFlightPoint(p, t)));
        return Finish(path, rules.Event, CourseGround.ToCourse(r.FinalPosition), cup);
    }

    /// <summary>Fastest ball the putting simulation accepts (wu/s); anything struck harder along the ground is capped.</summary>
    private const double MaxRollSpeed = 20;

    /// <summary>Fastest the ball can be going and still drop, for a given miss from the center of the cup.</summary>
    public static double DropSpeed(double offset) =>
        offset >= CaptureRadius ? 0 : CaptureSpeed * Math.Sqrt(1 - (offset / CaptureRadius) * (offset / CaptureRadius));

    /// <summary>
    /// The ball reaches the cup at <paramref name="near"/> (its closest point to the pin) moving along
    /// <paramref name="dir"/>: it drops, skips over, or lips out and rolls on. Adds the rest of the path.
    /// </summary>
    private (P2 Stop, Lie Lie, bool Holed) AtTheCup(List<FlightPoint> path, P2 near, P2 dir, double speed, double t)
    {
        var pin = Hole.Pin;
        double offset = near.DistanceTo(pin);
        if (speed <= DropSpeed(offset))
        {
            AddDrop(path, near, t);
            return (pin, Lie.Green, true);
        }

        P2 from, outDir;
        double outSpeed;
        if (offset < CaptureRadius * 0.4)
        {
            // Too fast and dead straight: hops the hole and carries on, a little slower.
            from = near; outDir = dir; outSpeed = speed * 0.75;
        }
        else
        {
            // Catches the edge: rides the rim around the cup, turning toward the side it caught, and spins out.
            // Deeper and slower balls go further round.
            double depth = 1 - offset / CaptureRadius;
            double turn = Math.Clamp((0.35 + 2.6 * depth) * Math.Min(1, CaptureSpeed / speed), 0.3, 2.8);
            var radial = near - pin;
            double side = radial.X * dir.Z - radial.Z * dir.X >= 0 ? 1 : -1;   // keep going the way it was rolling
            double rim = Math.Max(offset, CupRadius + 0.005), a0 = Math.Atan2(radial.Z, radial.X);
            double rimSpeed = Math.Max(speed * 0.8, 0.3), top = GroundAt(pin);
            int steps = Math.Max(4, (int)(turn * 8));
            for (int k = 1; k <= steps; k++)
            {
                double f = (double)k / steps, ang = a0 + side * turn * f;
                path.Add(new FlightPoint(t + turn * rim * f / rimSpeed, pin.X + rim * Math.Cos(ang), top - 0.012 * Math.Sin(Math.PI * f), pin.Z + rim * Math.Sin(ang)));
            }
            t += turn * rim / rimSpeed;
            double c = Math.Cos(side * turn), s = Math.Sin(side * turn);
            from = new P2(path[^1].X, path[^1].Z);
            outDir = new P2(dir.X * c - dir.Z * s, dir.X * s + dir.Z * c);
            outSpeed = speed * (0.45 + 0.25 * (1 - depth));
        }
        return RollFrom(path, from, outDir * outSpeed, t, cup: false);
    }

    /// <summary>Falls into the cup from <paramref name="at"/>: slides to the middle while dropping to the bottom.</summary>
    private void AddDrop(List<FlightPoint> path, P2 at, double t)
    {
        const int steps = 8;
        const double fall = 0.16;   // seconds
        double top = GroundAt(Hole.Pin);
        for (int k = 1; k <= steps; k++)
        {
            double f = (double)k / steps, inward = 1 - (1 - f) * (1 - f);
            var p = at + (Hole.Pin - at) * inward;
            path.Add(new FlightPoint(t + fall * f, p.X, top - CupDepth * f * f, p.Z));
        }
    }

    /// <summary>
    /// Reads the putt from the ball: the aim (heading) and starting speed (wu/s) that roll it into the cup at a
    /// comfortable pace (about 16 in past if it missed), allowing for the slope, worked out with trial putts through
    /// the engine. On flat ground the aim is straight at the pin. The result is cached for the ball's position.
    /// </summary>
    public (double Heading, double Speed) ReadPutt()
    {
        if (_read is { } r && r.Ball == Ball && r.Hole == HoleIndex && r.Physics == ActivePhysics.Version) return (r.Heading, r.Speed);
        var (heading, speed) = ReadPuttFrom(Ball, Lie);
        _read = (Ball, HoleIndex, heading, speed, ActivePhysics.Version);
        return (heading, speed);
    }

    /// <summary>The read (see <see cref="ReadPutt"/>) for a ball at <paramref name="ball"/> lying on <paramref name="lie"/>.</summary>
    private (double Heading, double Speed) ReadPuttFrom(P2 ball, Lie lie)
    {
        var pin = Hole.Pin;
        double straight = Heading(ball, pin), d = ball.DistanceTo(pin);
        double friction = RollDecel(lie);
        double rise = GroundAt(pin) - GroundAt(ball);
        double speed = Math.Sqrt(Math.Max(0.05, 2 * friction * (d + 0.4) + 2 * SlopeGravity * rise));
        double heading = straight;

        if (d > 0.3)
        {
            var across = new P2(-Math.Sin(straight), Math.Cos(straight));   // right of the line
            var ground = new CourseGround(Hole, Terrain, CourseGround.SurfaceFor(lie));
            // Where a putt passes the hole: sideways miss at its closest approach, the distance it rolls to get
            // there, and the total distance it rolls (engine putting simulation, no cup).
            (double Miss, double ToHole, double Total) Trial(double h, double v)
            {
                var trace = new PuttTrace(pin, across);
                Engine.SimulatePutt(new PuttingRequest
                {
                    Terrain = ground, StartX = ball.Z, StartY = ball.X, BallSpeed = Math.Min(v, MaxRollSpeed),
                    DirectionDegrees = h * 180 / Math.PI, Ground = ReadGroundOptions, TrajectorySampleIntervalSeconds = 1, Observer = trace,
                    Ball = ActivePhysics.Ball, Environment = ActivePhysics.Environment,
                });
                return (trace.Miss, trace.ToHole, trace.Rolled);
            }

            // Aim: bisect the sideways miss to zero within +-half of center (aiming further right moves the miss right).
            // False if it can't be done there (e.g. the putt rolls back).
            bool Aim(double center, double half, int steps, out double aimed)
            {
                double lo = center - half, hi = center + half;
                double missLo = Trial(lo, speed).Miss, missHi = Trial(hi, speed).Miss;
                aimed = center;
                if (Math.Sign(missLo) == Math.Sign(missHi)) return false;
                for (int k = 0; k < steps; k++)
                {
                    double mid = (lo + hi) / 2, m = Trial(mid, speed).Miss;
                    if (Math.Sign(m) == Math.Sign(missLo)) { lo = mid; missLo = m; } else hi = mid;
                }
                aimed = (lo + hi) / 2;
                return true;
            }

            for (int round = 0; round < 4; round++)
            {
                if (Terrain != null)
                {
                    // The first round looks wide (34 degrees each way, to a few thousandths of a degree); the later ones, with the
                    // pace changed a little, only round where the last one ended.
                    bool found = round == 0 ? Aim(straight, 0.6, 15, out double h) : Aim(heading, 0.08, 11, out h) || Aim(straight, 0.6, 15, out h);
                    if (!found) break;   // keep the last
                    heading = h;
                }
                // Pace: scale so it would roll ~16 in past the hole.
                var (_, toHole, total) = Trial(heading, speed);
                if (total < 0.01) break;
                double want = toHole + 0.4;
                double scale = Math.Clamp(Math.Sqrt(want / total), 0.7, 1.4);
                speed *= scale;
                if (round >= 1 && Math.Abs(scale - 1) < 0.003) break;   // settled
            }
        }
        return (heading, speed);
    }

    /// <summary>Putt reads use a coarser ground step than play (a read rolls dozens of trial putts).</summary>
    private static readonly GroundOptions ReadGroundOptions = GroundOptions.Default with { TimeStepSeconds = 1.0 / 480 };

    /// <summary>Follows a trial putt: closest approach to the pin, sideways miss there, and distance rolled.</summary>
    private sealed class PuttTrace : IGroundObserver
    {
        private readonly P2 _pin, _across;
        private P2? _last;
        private double _best = double.MaxValue;

        public PuttTrace(P2 pin, P2 across) { _pin = pin; _across = across; }

        public double Miss { get; private set; }
        public double ToHole { get; private set; }
        public double Rolled { get; private set; }

        public bool ShouldStop(in BallState s, double time, GroundEventKind kind)
        {
            var p = CourseGround.ToCourse(s.Position);
            if (_last is { } q) Rolled += p.DistanceTo(q);
            _last = p;
            double dist = p.DistanceTo(_pin);
            if (dist < _best)
            {
                _best = dist;
                Miss = (p - _pin).X * _across.X + (p - _pin).Z * _across.Z;
                ToHole = Rolled;
            }
            return false;
        }
    }

    /// <summary>Rotates a flight from its own frame (X along the aim line) onto the hole, starting at <paramref name="origin"/>.</summary>
    public static List<FlightPoint> Place(IReadOnlyList<FlightPoint> pts, P2 origin, double headingRad)
    {
        double c = Math.Cos(headingRad), s = Math.Sin(headingRad);
        return pts.Select(p => p with { X = origin.X + p.X * c - p.Z * s, Z = origin.Z + p.X * s + p.Z * c }).ToList();
    }

    private static double Offline(P2 start, P2 rest, double heading)
    {
        var d = rest - start;
        return -Math.Sin(heading) * d.X + Math.Cos(heading) * d.Z;
    }

    public static string LieName(Lie lie) => lie switch
    {
        Lie.OutOfBounds => "Out of bounds", Lie.DeepRough => "Deep rough", Lie.CartPath => "Cart path", Lie.PineStraw => "Pine straw", Lie.Waste => "Waste area", _ => lie.ToString(),
    };

    public static string ScoreName(int strokes, int par) => (strokes - par) switch
    {
        _ when strokes == 1 => "Hole in one",
        <= -3 => "Albatross", -2 => "Eagle", -1 => "Birdie", 0 => "Par", 1 => "Bogey", 2 => "Double bogey",
        var d => $"+{d}",
    };
}
