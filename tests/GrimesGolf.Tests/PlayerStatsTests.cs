using GrimesGolf.Core.Course;
using GrimesGolf.Core.Storage;
using Xunit;

namespace GrimesGolf.Tests;

public class PlayerStatsTests
{
    private static readonly DateTime Start = new(2026, 11, 9, 18, 0, 0);

    private static ShotRecord Shot(int minute, string club, int hole, int stroke, Lie from, Lie to, string? result = null,
        double carry = 150, double mph = 110, string player = "Jared") =>
        new ShotRecord(Start.AddMinutes(minute), player, club, false, false, mph, 12, 0, 3000, 0, null, carry, carry + 10, 0, 25)
            { Course = "Deer Run", Hole = hole, Stroke = stroke, Lie = from, RestLie = to, Result = result };

    private static SavedRound Round(params int?[] scores) =>
        new("Deer Run", Start, Start.AddHours(1), HouseRules.Strict, new[] { 4, 3 },
            new[] { new SavedRound.Card("Jared", false, scores, new SavedRound.Position(1, 0, 0, Lie.Green, 0, true, 3, false), 0) }, 0);

    [Fact]
    public void FairwaysGreensAndPuttsComeFromTheShotsOfEachHole()
    {
        var shots = new[]
        {
            // Hole 1, par 4: drive in the fairway, on in 2, two putts (the second a gimme with no shot saved): 4.
            Shot(1, "DR", 1, 1, Lie.Tee, Lie.Fairway, carry: 250, mph: 150),
            Shot(2, "I8", 1, 2, Lie.Fairway, Lie.Green),
            Shot(3, "PT", 1, 3, Lie.Green, Lie.Green, "Tapped in. Par"),
            // Hole 2, par 3: missed the green, chipped in: 3 (no putts; a par 3's tee shot isn't a fairway).
            Shot(5, "I7", 2, 1, Lie.Tee, Lie.Rough),
            Shot(6, "SW", 2, 2, Lie.Rough, Lie.Green, "Holed! Birdie"),
            // Not this player's, a range drive of theirs, and an on-screen swing.
            Shot(7, "DR", 1, 1, Lie.Tee, Lie.Rough, player: "Mike"),
            Shot(90, "DR", 0, 0, Lie.Tee, Lie.Fairway, carry: 230, mph: 140) with { Course = null, Hole = null, Stroke = null },
            Shot(91, "DR", 0, 0, Lie.Tee, Lie.Fairway, carry: 999, mph: 999) with { Course = null, Hole = null, Stroke = null, Demo = true },
        };

        var stats = PlayerStats.Of(new[] { Round(4, 2) }, shots, "jared");

        Assert.Equal(1, stats.Rounds);
        Assert.Equal(18 * 6 / 2.0, stats.Score);        // 6 strokes over 2 holes
        Assert.Equal(-9, stats.ScoreToPar);
        Assert.Equal(100, stats.FairwaysPct);
        Assert.Equal(50, stats.GreensPct);              // on in 2 on the par 4; on the par 3 only when it went in
        Assert.Equal(18, stats.Putts);                  // 2 putts over 2 holes
        Assert.Equal(240, stats.DriverCarry);
        Assert.Equal(145, stats.DriverMph);
        Assert.Equal(StatRating.Good, stats.ScoreRating);
        Assert.Equal(StatRating.Good, stats.CarryRating);
        Assert.Equal(StatRating.Average, stats.MphRating);
        Assert.Equal(StatRating.Good, stats.PuttsRating);
    }

    [Fact]
    public void RoundsWithoutThePlayerOrScoresDontCount()
    {
        var mike = Round(4, 3) with { Players = new[] { new SavedRound.Card("Mike", false, new int?[] { 4, 3 }, new SavedRound.Position(1, 0, 0, Lie.Green, 0, true, 3, false), 0) } };

        var stats = PlayerStats.Of(new[] { mike, Round(null, null), Round(6, 5) }, Array.Empty<ShotRecord>(), "Jared");

        Assert.Equal(1, stats.Rounds);
        Assert.Equal(99, stats.Score);
        Assert.Equal(StatRating.Poor, stats.ScoreRating);
        Assert.Null(stats.FairwaysPct);
        Assert.Null(stats.Putts);
        Assert.Equal(StatRating.None, stats.PuttsRating);
    }
}
