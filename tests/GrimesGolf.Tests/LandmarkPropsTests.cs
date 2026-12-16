using GrimesGolf.Core;
using GrimesGolf.Core.Audio;
using GrimesGolf.Core.Course;
using GrimesGolf.Core.Storage;
using Xunit;

namespace GrimesGolf.Tests;

/// <summary>The prop library's placing and play shapes, and the crowds' reactions (docs/regional-scenery-plan.md, L2).</summary>
public class LandmarkPropsTests
{
    // One world unit per 0.00001 degree each way, from 33 N 82 W.
    private static readonly GeoFrame Frame = new(33, -82, 100000, 100000);

    // ---- reading and placing -------------------------------------------------------------------------------------

    [Fact]
    public void Props_are_read_and_placed_in_the_course_s_frame()
    {
        var marks = CourseLandmarks.Parse("""
            { "props": [
                { "kind": "grandstand", "at": [33.0001, -81.9998], "facing": 90, "seats": 1000, "crowd": true },
                { "kind": "TV Tower", "at": [33.0002, -82.0], "facing": 180 },
                { "kind": "grandstand", "at": [33.0003, -82.0] },
                { "kind": "rope-line", "at": [33.0004, -82.0], "facing": 0, "seats": 40, "crowd": true },
                { "kind": "space-elevator", "at": [33.0005, -82.0] }
              ] }
            """, Frame);
        Assert.NotSame(CourseLandmarks.None, marks);
        Assert.Empty(marks.StoneBridges);
        Assert.Equal(5, marks.Props.Count);
        Assert.Equal("tv tower", marks.Props[1].Kind);

        var placed = LandmarkProps.Place(marks.Props);
        Assert.Equal(4, placed.Count);   // (the kind this version doesn't know is left out)
        var stand = placed[0];
        Assert.Equal(PropKind.Grandstand, stand.Kind);
        Assert.Equal(10, stand.At.X, 6);
        Assert.Equal(20, stand.At.Z, 6);
        Assert.Equal(1000, stand.Seats);
        Assert.True(stand.Crowd);
        // Facing east, 90 degrees, is along +Z; its right hand is south, −X.
        Assert.Equal(0, stand.Forward.X, 9);
        Assert.Equal(1, stand.Forward.Z, 9);
        Assert.Equal(-1, stand.Right.X, 9);
        Assert.Equal(PropKind.TvTower, placed[1].Kind);
        Assert.False(placed[1].Crowd);
        Assert.Equal(PropShapes.DefaultSeats, placed[2].Seats);   // a grandstand with no size given
        Assert.Equal(PropKind.RopeLine, placed[3].Kind);
    }

    [Theory]
    [InlineData("""{ "props": "everywhere" }""")]
    [InlineData("""{ "props": [7, "grandstand", { "kind": "grandstand" }, { "at": [33.0, -82.0] }, { "kind": "tent", "at": [33.0] }, { "kind": "tent", "at": [95, 0] }, { "kind": 4, "at": [33, -82] }] }""")]
    public void Props_that_cant_be_read_are_left_out(string json)
    {
        Assert.Empty(LandmarkProps.Parse(json, Frame));
        Assert.Same(CourseLandmarks.None, CourseLandmarks.Parse(json, Frame));
    }

    [Theory]
    [InlineData("grandstand", PropKind.Grandstand)]
    [InlineData("tv-tower", PropKind.TvTower)]
    [InlineData("Covered Bridge", PropKind.CoveredBridge)]
    [InlineData("rope_line", PropKind.RopeLine)]
    [InlineData("hospitality-tent", PropKind.Tent)]
    [InlineData("windmill", PropKind.Windmill)]
    [InlineData("lighthouse", PropKind.Lighthouse)]
    [InlineData("leaderboard", PropKind.Leaderboard)]
    public void A_prop_s_name_is_its_kind_however_it_s_written(string name, PropKind kind) => Assert.Equal(kind, LandmarkProps.KindOf(name));

    [Theory]
    [InlineData(PropShapes.Small)]
    [InlineData(PropShapes.Medium)]
    [InlineData(PropShapes.Large)]
    public void A_grandstand_seats_at_least_what_it_was_asked_for_wide_and_shallow(int seats)
    {
        var (rows, perRow) = PropShapes.Seating(seats);
        Assert.True(rows * perRow >= seats);
        Assert.True(rows * perRow < seats + rows);
        var (width, depth) = PropShapes.StandSize(seats);
        Assert.True(width > depth, $"{width} x {depth}");
    }

    [Fact]
    public void The_georgia_pines_grandstands_are_round_its_18th_green()
    {
        string? dir = AppContext.BaseDirectory;
        while (dir != null && !Directory.Exists(Path.Combine(dir, "tools", "landmarks"))) dir = Path.GetDirectoryName(dir);
        var props = LandmarkProps.Parse(File.ReadAllText(Path.Combine(dir!, "tools", "landmarks", "georgia-pines.json")), Frame);
        var placed = LandmarkProps.Place(props);
        Assert.Equal(props.Count, placed.Count);
        Assert.Equal(3, placed.Count(p => p.Kind == PropKind.Grandstand && p.Crowd));
    }

    // ---- in play -------------------------------------------------------------------------------------------------

    /// <summary>A 400-seat grandstand at (100, 0) on flat ground facing −X (toward the origin): its front row is at X = 100 − depth/2.</summary>
    private static PlacedProp Stand() => new(PropKind.Grandstand, new P2(100, 0), Math.PI, 400, true);

    [Fact]
    public void A_ball_into_the_front_of_a_grandstand_comes_back_off_it()
    {
        var field = new PropField([Stand()], null);
        double front = 100 - PropShapes.StandSize(400).Depth / 2;
        Assert.True(field.Meets(new P2(front + 0.2, 0), 0.5, new P2(0, 0), out var away));
        Assert.Equal(-1, away.X, 6);   // back toward the green
        Assert.Equal(0, away.Z, 6);
        Assert.False(field.Meets(new P2(front - 0.2, 0), 0.5, new P2(0, 0), out _));
        // Over the front row, but not the back one.
        Assert.False(field.Meets(new P2(front + 0.4, 0), 2.5, new P2(0, 0), out _));
        Assert.True(field.Meets(new P2(103, 0), 2.5, new P2(0, 0), out _));
        // Past its end.
        Assert.False(field.Meets(new P2(100, 20), 0.8, new P2(0, 0), out _));
    }

    [Fact]
    public void A_ball_coming_down_on_top_of_one_has_no_face_to_come_off()
    {
        var field = new PropField([new PlacedProp(PropKind.Tent, new P2(50, 50), 0, 0, false)], null);
        Assert.True(field.Meets(new P2(50, 50), (PropShapes.TentEave + PropShapes.TentPeak) / 2 - 0.1, new P2(0, 0), out var away));
        Assert.Equal(0, away.Length, 9);
    }

    [Fact]
    public void A_ball_played_from_beside_a_prop_isn_t_stopped_by_it()
    {
        var field = new PropField([Stand()], null);
        Assert.False(field.Meets(new P2(101, 0), 1, new P2(100.5, 0), out _));
    }

    [Fact]
    public void A_course_s_grandstand_stops_a_ball_with_no_trees_surveyed()
    {
        var hole = TestCourse.Holes[0];
        var course = new Course("Somewhere", new[] { hole })
        {
            Frame = Frame,
            Landmarks = CourseLandmarks.Parse("""{ "props": [{ "kind": "grandstand", "at": [33.003, -82.0], "facing": 180, "seats": 400 }] }""", Frame),
        };
        Assert.Null(course.Trees);
        var obstacles = course.Obstacles;
        Assert.NotNull(obstacles);
        // A ball rolling along X into the stand's front, which is at X = 300 − depth/2.
        var path = Enumerable.Range(0, 400).Select(i => new FlightPoint(i * 0.05, i * 1.0, 0.3, 0)).ToList();
        var hit = obstacles!.FirstContact(path, new P2(0, 0), new Random(1));
        Assert.NotNull(hit);
        Assert.True(hit!.Value.Trunk);
        Assert.InRange(hit.Value.At.X, 300 - PropShapes.StandSize(400).Depth / 2, 300 - PropShapes.StandSize(400).Depth / 2 + 1);
        Assert.True(hit.Value.TreeAt.X > hit.Value.At.X);   // (so it comes off as from a trunk on the far side: back the way it came)

        Assert.Null(new Course("Nowhere", new[] { hole }).Obstacles);
    }

    // ---- crowds --------------------------------------------------------------------------------------------------

    private static readonly P2 Pin = new(0, 0);
    private static P2 Feet(double feet) => new(feet * Units.FeetToWorld, 0);
    private static P2 Yards(double yards) => new(-yards * Units.YardsToWorld, 0);

    [Theory]
    [InlineData(150, 0, Lie.Green, true, CrowdReaction.Roar)]          // holed from the fairway
    [InlineData(150, 2, Lie.Green, false, CrowdReaction.Roar)]         // stuck to two feet
    [InlineData(150, 50, Lie.Green, false, CrowdReaction.Applause)]    // on the green
    [InlineData(150, 0, Lie.Water, false, CrowdReaction.Boo)]          // in the water
    [InlineData(150, 60, Lie.Bunker, false, CrowdReaction.Groan)]      // missed the green
    [InlineData(150, 0, Lie.OutOfBounds, false, CrowdReaction.Groan)]
    [InlineData(400, 600, Lie.Fairway, false, CrowdReaction.None)]     // a drive down the fairway
    [InlineData(400, 120, Lie.Rough, false, CrowdReaction.None)]       // laid up short, from too far to be going for it
    [InlineData(150, 300, Lie.Rough, false, CrowdReaction.None)]       // nowhere near
    public void A_shot_s_finish_says_how_the_crowd_takes_it(double fromYards, double leftFeet, Lie lie, bool holed, CrowdReaction reaction)
    {
        var rest = holed ? Pin : Feet(leftFeet);
        Assert.Equal(reaction, CrowdReactions.Choose(holed, rest, lie, Yards(fromYards), Lie.Fairway, Pin).Reaction);
    }

    [Fact]
    public void Putts_get_a_quieter_crowd()
    {
        // A long one holed is a roar, a short one a polite hand.
        Assert.Equal(CrowdReaction.Roar, CrowdReactions.Choose(true, Pin, Lie.Green, Feet(30), Lie.Green, Pin).Reaction);
        var tap = CrowdReactions.Choose(true, Pin, Lie.Green, Feet(4), Lie.Green, Pin);
        Assert.Equal(CrowdReaction.Applause, tap.Reaction);
        Assert.True(tap.Level < 0.5);
        // A lag to tap-in range (tapped in as a gimme: the hole is over, but the ball didn't drop) is a few hands.
        Assert.Equal(CrowdReaction.Applause, CrowdReactions.Choose(true, Feet(2), Lie.Green, Feet(40), Lie.Green, Pin).Reaction);
        // Just missed: an "ooh". Left five feet short: nothing.
        Assert.Equal(CrowdReaction.Groan, CrowdReactions.Choose(false, Feet(1), Lie.Green, Feet(15), Lie.Green, Pin).Reaction);
        Assert.Equal(CrowdReaction.None, CrowdReactions.Choose(false, Feet(5), Lie.Green, Feet(25), Lie.Green, Pin).Reaction);
    }

    [Fact]
    public void Applause_is_louder_the_closer_the_ball()
    {
        double near = CrowdReactions.Choose(false, Feet(8), Lie.Green, Yards(150), Lie.Fairway, Pin).Level;
        double far = CrowdReactions.Choose(false, Feet(45), Lie.Green, Yards(150), Lie.Fairway, Pin).Level;
        Assert.True(near > far, $"{near} vs {far}");
        Assert.InRange(far, 0.2, 1);
    }

    [Fact]
    public void Where_it_was_played_from_comes_from_the_hole()
    {
        // The par 3 over water: a tee shot into the pond is booed.
        var hole = TestCourse.Holes[1];
        var flight = new FlightResult(new[] { new FlightPoint(0, 0, 0, 0) }, 0, 0, 0, 0, 0, 0, 0);
        var wet = new ShotOutcome(flight, hole.Tee, new P2(85 * Units.YardsToWorld, 0), Lie.Water, hole.Tee, false, 1, 2, "In the water.");
        Assert.Equal(CrowdReaction.Boo, CrowdReactions.Choose(wet, hole).Reaction);
        var close = wet with { Rest = hole.Pin + new P2(1.5 * Units.FeetToWorld, 0), RestLie = Lie.Green, Penalty = 0 };
        Assert.Equal(CrowdReaction.Roar, CrowdReactions.Choose(close, hole).Reaction);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(60, true)]
    [InlineData(CrowdReactions.Earshot, true)]
    [InlineData(CrowdReactions.Earshot + 1, false)]
    [InlineData(400, false)]
    public void Only_a_crowd_in_earshot_of_the_ball_reacts(double away, bool hears) =>
        Assert.Equal(hears, CrowdReactions.InEarshot(new P2(10, 20), new P2(10 + away * 0.6, 20 + away * 0.8)));

    [Fact]
    public void A_rope_line_s_crowd_stands_behind_it()
    {
        var rope = new PlacedProp(PropKind.RopeLine, new P2(0, 0), 0, 30, true);   // facing +X
        Assert.True(PropShapes.CrowdAt(rope).X < 0);
        Assert.Empty(PropShapes.Solids(rope));
    }

    // ---- sound and the setting ---------------------------------------------------------------------------------------

    [Fact]
    public void The_murmur_is_a_seamless_loop_and_the_boo_and_groan_are_heard()
    {
        var murmur = CrowdNoise.Murmur();
        Assert.Equal((int)(CrowdNoise.MurmurSeconds * CrowdNoise.SampleRate), murmur.Length);
        Assert.Equal(murmur, CrowdNoise.Murmur());   // the same every time
        // No click where it comes round: the last sample runs into the first as any two neighbors do.
        int biggestStep = 0;
        for (int i = 1; i < murmur.Length; i++) biggestStep = Math.Max(biggestStep, Math.Abs(murmur[i] - murmur[i - 1]));
        Assert.True(Math.Abs(murmur[0] - murmur[^1]) <= biggestStep);
        Assert.InRange(Rms(murmur), 0.03, 0.25);

        foreach (var sound in new[] { CrowdNoise.Boo(SoundSynth.SampleRate), CrowdNoise.Groan(SoundSynth.SampleRate) })
        {
            var s = CrowdNoise.Finish(sound);
            Assert.InRange(Rms(s), 0.05, 0.5);
            Assert.True(s.Max(v => Math.Abs((int)v)) < short.MaxValue);
        }
    }

    /// <summary>
    /// The voices once had next to nothing above 1.5 kHz (under 3% of their energy), and sounded as if through a wall.
    /// Speech has about a tenth of it there; much more than a quarter would be hiss.
    /// </summary>
    [Fact]
    public void The_crowd_s_voices_are_as_bright_as_voices_are()
    {
        Assert.InRange(Above(CrowdNoise.Murmur(), CrowdNoise.SampleRate, 1500), 0.07, 0.25);
        Assert.InRange(Above(CrowdNoise.Finish(CrowdNoise.Boo(SoundSynth.SampleRate)), SoundSynth.SampleRate, 1500), 0.05, 0.25);
        Assert.InRange(Above(CrowdNoise.Finish(CrowdNoise.Groan(SoundSynth.SampleRate)), SoundSynth.SampleRate, 1500), 0.05, 0.25);
    }

    /// <summary>The share of a sound's energy above a frequency (a plain Fourier sum over a stretch from its middle).</summary>
    private static double Above(short[] s, int rate, double hz)
    {
        const int n = 4096;
        double low = 0, high = 0;
        for (int part = 1; part <= 4; part++)
        {
            int at = (s.Length - n) * part / 5;
            for (int k = 4; k < n / 2; k += 2)
            {
                double re = 0, im = 0, w = 2 * Math.PI * k / n;
                for (int i = 0; i < n; i++)
                {
                    double v = s[at + i] * (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / n));
                    re += v * Math.Cos(w * i); im -= v * Math.Sin(w * i);
                }
                double power = re * re + im * im;
                if ((double)k * rate / n > hz) high += power; else low += power;
            }
        }
        return high / (low + high);
    }

    private static double Rms(short[] s) => Math.Sqrt(s.Average(v => (double)v * v)) / short.MaxValue;

    [Fact]
    public void Tournament_day_is_on_unless_it_s_switched_off()
    {
        string dir = Path.Combine(Path.GetTempPath(), "gg-tournament-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, AppSettings.FileName), "{}");
            Assert.True(AppSettings.Load(dir, _ => { }).TournamentDay);
            (AppSettings.Defaults with { TournamentDay = false }).Save(dir);
            Assert.False(AppSettings.Load(dir).TournamentDay);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
