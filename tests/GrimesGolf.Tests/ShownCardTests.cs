using GrimesGolf.Core.Course;
using Xunit;

namespace GrimesGolf.Tests;

public sealed class ShownCardTests
{
    private static readonly Course Ours = new("Test", TestCourse.Holes);
    private static readonly Dictionary<TeeColor, IReadOnlyList<Hole>> Teed =
        Enum.GetValues<TeeColor>().ToDictionary(t => t, t => TeeBoxes.Play(Ours, t).Holes);

    /// <summary>Our length of hole <paramref name="number"/> from these tees, yd.</summary>
    private static double Ours_(TeeColor tees, int number) => Teed[tees].Single(h => h.Number == number).LengthYards;

    /// <summary>
    /// A card for the test course: for each tee set (its color), each hole's yardage from <paramref name="yards"/>
    /// given the hole number; the pars are ours unless <paramref name="par"/> says otherwise.
    /// </summary>
    private static Scorecard Card(MatchConfidence confidence, Dictionary<string, Func<int, double>> yards, Func<int, int>? par = null,
        params ScorecardTee[] tees) =>
        new(Scorecard.OpenGolfApi, "x", "2026-12-12T10:00:00Z", Scorecard.OpenGolfApiCredit, new ScorecardMatchInfo(confidence, 1, 0.2, "name and place"),
            "Test", null, null, 0, 0, null, null, null, null, tees,
            TestCourse.Holes.Select(h => new ScorecardHole(h.Number, par?.Invoke(h.Number) ?? h.Par, null,
                yards.ToDictionary(y => y.Key, y => (int)Math.Round(y.Value(h.Number))))).ToList(), []);

    /// <summary>Gold fits our blue tees, the card's "blue" our white ones, red our red; green fits nothing.</summary>
    private static Scorecard Typical(MatchConfidence confidence = MatchConfidence.High) => Card(confidence, new()
        {
            ["gold"] = n => Ours_(TeeColor.Blue, n) * 1.01,
            ["blue"] = n => Ours_(TeeColor.White, n) * 0.99,
            ["red"] = n => Ours_(TeeColor.Red, n),
            ["green"] = n => Ours_(TeeColor.Red, n) * 0.6,
        }, null,
        new ScorecardTee("Gold", "gold", "Male", 71.2, 131, 12, null),
        new ScorecardTee("Blue", "blue", "Male", 69.8, 127, 12, null),
        new ScorecardTee("Red", "red", "Male", 66.0, 115, 12, null),
        new ScorecardTee("Red", "red", "Female", 70.5, 122, 12, null));

    [Fact]
    public void Each_of_our_tees_takes_the_cards_set_that_fits_it()
    {
        var shown = ShownCard.For(Typical(), Ours, Teed)!;
        Assert.Equal("gold", shown.For(TeeColor.Blue)!.Key);
        Assert.Equal("Blue", shown.For(TeeColor.White)!.Name);     // the card's name, whatever ours is
        Assert.Equal("red", shown.For(TeeColor.Red)!.Key);
        // The men's rating where a set is rated for both.
        Assert.Equal("Rating 66.0 · Slope 115", shown.For(TeeColor.Red)!.RatingText);
        Assert.Equal(Scorecard.OpenGolfApiCredit, shown.Credit);
        var first = Teed[TeeColor.Blue][0];
        Assert.Equal(Math.Round(first.LengthYards * 1.01), shown.Yards(TeeColor.Blue, first));
    }

    [Fact]
    public void A_set_of_our_tees_name_wins_where_it_fits_nearly_as_well()
    {
        var card = Card(MatchConfidence.High, new()
        {
            ["black"] = n => Ours_(TeeColor.Blue, n) * 1.005,
            ["blue"] = n => Ours_(TeeColor.Blue, n) * 1.02,
        });
        var shown = ShownCard.For(card, Ours, Teed)!;
        Assert.Equal("blue", shown.For(TeeColor.Blue)!.Key);
        Assert.Equal("Blue", shown.For(TeeColor.Blue)!.Name);    // (named from its color where the card lists no such tee set)
        Assert.Equal("", shown.For(TeeColor.Blue)!.RatingText);
    }

    [Fact]
    public void A_hole_the_card_disagrees_on_shows_our_length()
    {
        var card = Card(MatchConfidence.High, new() { ["blue"] = n => n == 2 ? 260 : Ours_(TeeColor.Blue, n) });
        var shown = ShownCard.For(card, Ours, Teed)!;
        var two = Teed[TeeColor.Blue].Single(h => h.Number == 2);
        Assert.Equal(two.LengthYards, shown.Yards(TeeColor.Blue, two));
        Assert.Equal(2, shown.For(TeeColor.Blue)!.Holes.Count);
        // Our white and red tees, which nothing on the card fits, show our lengths.
        Assert.Null(shown.For(TeeColor.Red));
        var red = Teed[TeeColor.Red];
        Assert.Equal(red.Sum(h => h.LengthYards), shown.Yards(TeeColor.Red, red));
    }

    [Theory]
    [InlineData(MatchConfidence.High, true)]
    [InlineData(MatchConfidence.Medium, true)]
    [InlineData(MatchConfidence.Given, true)]      // chosen by hand with --id
    [InlineData(MatchConfidence.Low, false)]
    [InlineData(MatchConfidence.None, false)]
    public void Only_a_sure_match_is_shown(MatchConfidence confidence, bool shown) =>
        Assert.Equal(shown, ShownCard.For(Typical(confidence), Ours, Teed) != null);

    [Fact]
    public void A_card_that_doesnt_look_like_the_course_isnt_shown()
    {
        var card = Card(MatchConfidence.High, new() { ["blue"] = n => Ours_(TeeColor.Blue, n) }, par: _ => 3);
        Assert.True(ScorecardCheck.Compare(ScorecardCheck.Measure(Ours), card).Doubtful);
        Assert.Null(ShownCard.For(card, Ours, Teed));
        Assert.Null(ShownCard.For(null, Ours, Teed));
    }

    [Fact]
    public void A_women_only_rating_says_so()
    {
        var tee = new FittedTee("red", "Red", "Female", 70.5, 122, new Dictionary<int, int>());
        Assert.Equal("Rating 70.5 · Slope 122 (women's)", tee.RatingText);
    }

    [Fact]
    public void Without_a_card_the_game_shows_our_lengths_and_credits()
    {
        var course = Ours with { Credit = "Map" };
        var hole = course.Holes[0];
        Assert.Equal(hole.LengthYards, ShownCard.YardsOf(course, hole));
        Assert.Equal("Map", ShownCard.CreditOf(course));
        var carded = course with { Card = new Lazy<ShownCard?>(() => ShownCard.For(Typical(), Ours, Teed)) };
        Assert.Equal(Math.Round(hole.LengthYards * 1.01), ShownCard.YardsOf(carded, hole));
        Assert.Equal($"Map\nYardages, rating and slope {Scorecard.OpenGolfApiCredit}", ShownCard.CreditOf(carded));
    }

    [Fact]
    public void A_card_with_lists_left_out_still_reads()
    {
        var card = Scorecard.Parse("""{"source":"OpenGolfAPI","sourceId":"x","fetched":"","credit":"c","name":"N","lat":0,"lng":0}""");
        Assert.Empty(card.Holes);
        Assert.Empty(card.Tees);
        Assert.Null(ShownCard.For(card, Ours, Teed));
    }
}
