using GrimesGolf.Core;
using GrimesGolf.Core.Course;
using Xunit;

namespace GrimesGolf.Tests;

public class AutoPuttTests
{
    /// <summary>The share of 1-putts and 3-putts over <paramref name="n"/> auto-putted balls <paramref name="feet"/> from the hole.</summary>
    internal static (double One, double Three, double Average) Rates(double feet, int n, int hole = 2)
    {
        var round = new HoleRound(TestCourse.Holes) { AutoPutt = true };
        round.StartHole(hole);
        var pin = round.Hole.Pin;
        int one = 0, three = 0, total = 0;
        for (int i = 0; i < n; i++)
        {
            // Round the hole, so no one line across the green decides it.
            double a = 2 * Math.PI * i / n;
            var at = pin + new P2(Math.Cos(a), Math.Sin(a)) * (feet * Units.FeetToWorld);
            if (round.Hole.LieAt(at) != Lie.Green) continue;
            round.Place(at);
            var o = round.Play(new RangeShot(5 + i * 0.001, 0, 0, 0, 0, null, null), true, 0);
            Assert.True(o.Holed, o.Message);
            total++;
            Assert.InRange(round.Strokes, 1, AutoPutter.MaxPutts);
            if (round.Strokes == 1) one++;
            if (round.Strokes == 3) three++;
        }
        return ((double)one / total, (double)three / total, 0);
    }

    [Fact]
    public void InsideTwoFeetIsATapIn()
    {
        var (one, _, _) = Rates(1.5, 12);
        Assert.Equal(1, one);
    }

    [Fact]
    public void ShortPuttsMostlyDrop()
    {
        var (one, three, _) = Rates(4, 60);
        Assert.True(one > 0.7, $"{one:P0} holed from 4 ft");
        Assert.True(three < 0.05, $"{three:P0} three-putts from 4 ft");
    }

    [Fact]
    public void LongPuttsAreMostlyTwoNotAlwaysThree()
    {
        // The point of it: a ball on the green but a long way off is usually two putts, sometimes one, now and then three.
        var (one, three, _) = Rates(30, 150);
        Assert.True(three < 0.25, $"{three:P0} three-putts from 30 ft");
        Assert.True(one < 0.3, $"{one:P0} holed from 30 ft");
        Assert.True(1 - one - three > 0.5, $"{1 - one - three:P0} two-putts from 30 ft");
    }

    [Fact]
    public void TheRulesSummarySaysWhenTheMonitorSwitchedItOn()
    {
        var rules = new HouseRules(Mulligans: 2, GimmeUnits: 6 * Units.FeetToWorld, PickUpAtDoublePar: true);
        Assert.Equal("2 mulligans each, 6 ft gimmes, pick up at double par", rules.Summary());
        Assert.Equal("2 mulligans each, auto-putting (the launch monitor can't read putts), pick up at double par", rules.Summary(monitorCantPutt: true));
        Assert.Equal("2 mulligans each, auto-putting, pick up at double par", (rules with { AutoPutt = true }).Summary());
    }

    [Fact]
    public void ThePuttsAreDescribed()
    {
        double ft = Units.FeetToWorld;
        Assert.Equal("Tapped in from 1 ft", AutoPutter.Describe(1 * ft, [], 1));
        Assert.Equal("Holed from 14 ft", AutoPutter.Describe(14 * ft, [], 1));
        Assert.Equal("2 putts from 34 ft (the first to 3 ft)", AutoPutter.Describe(34 * ft, [3 * ft], 2));
    }

    [Fact]
    public void OnePlayerAutoPuttsWhileAnotherPutts()
    {
        // A monitor that can't read putts switches it on for its own player only.
        var match = new Match(TestCourse.Holes, null, [new Golfer("Putts"), new Golfer("Garmin")], new HouseRules(GimmeUnits: 0));
        match.StartHole(0);
        match.SetAutoPutt(1, true);
        Assert.False(match.AutoPutts(0));
        Assert.True(match.AutoPutts(1));

        var pin = match.Rounds[0].Hole.Pin;
        var at = pin + new P2(10 * Units.FeetToWorld, 0);
        var nudge = new RangeShot(1, 0, 0, 0, 0, null, null);

        var putts = match.Rounds[0];
        putts.Place(at);
        var o = putts.Play(nudge, true, putts.DefaultAimHeading());
        Assert.False(o.Holed);   // their own putt, and it was a poor one
        Assert.Equal(1, putts.Strokes);

        var garmin = match.Rounds[1];
        garmin.Place(at);
        o = garmin.Play(nudge, true, garmin.DefaultAimHeading());
        Assert.True(o.Holed, o.Message);   // on the green: putted out, whatever the shot
        Assert.InRange(garmin.Strokes, 1, AutoPutter.MaxPutts);

        // The house rule switches it on for everyone, and a monitor can't switch it off.
        var all = new Match(TestCourse.Holes, null, [new Golfer("A"), new Golfer("B")], new HouseRules(AutoPutt: true));
        all.SetAutoPutt(0, false);
        Assert.True(all.AutoPutts(0) && all.AutoPutts(1));
    }
}
