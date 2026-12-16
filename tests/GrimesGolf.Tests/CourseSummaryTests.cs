using GrimesGolf.Core.Course;
using Xunit;

namespace GrimesGolf.Tests;

public sealed class CourseSummaryTests
{
    [Fact]
    public void A_summary_read_from_the_map_alone_matches_the_loaded_course()
    {
        var entry = CourseLibrary.All.Single(e => e.Pack.Id == "deer-run");
        var light = CourseSummary.Of(entry.Pack.Load(ground: false, trees: false, shapeWater: false));
        Assert.Equal(CourseSummary.Of(entry.Load()), light);
        Assert.Equal(light, entry.Summary());
        Assert.Equal(18, light.Holes);
    }

    [Fact]
    public void The_summary_reads_as_the_stats_line() =>
        Assert.Equal("18 holes  ·  Par 72  ·  6,412 yd", new CourseSummary(18, 72, 6412).ToString());

    [Theory]
    [InlineData("Moulton, AL", "Alabama")]
    [InlineData("Hollister, mo", "Missouri")]
    [InlineData("Mississippi", "Mississippi")]
    [InlineData("Pinehurst, North Carolina", "North Carolina")]
    [InlineData("St Andrews, Scotland", "Scotland")]
    [InlineData("Dallas, TX ", "Texas")]
    [InlineData(null, null)]
    [InlineData("  ", null)]
    [InlineData("Somewhere,", null)]
    public void A_place_is_in_a_state(string? place, string? state) => Assert.Equal(state, CoursePlace.State(place));

    [Theory]
    [InlineData(null, "", true)]
    [InlineData(null, "deer", true)]
    [InlineData(null, "run deer", true)]
    [InlineData(null, "moulton", true)]
    [InlineData(null, "alabama", true)]          // the state's full name, though the place says AL
    [InlineData(null, "deer georgia", false)]
    [InlineData("Alabama", "", true)]
    [InlineData("alabama", "deer", true)]
    [InlineData("Georgia", "", false)]
    [InlineData("Alabama", "pines", false)]
    public void A_course_matches_a_state_and_a_search(string? state, string search, bool matches) =>
        Assert.Equal(matches, CoursePlace.Matches("Deer Run (Moulton, AL)", "Moulton, AL", state, search));

    [Fact]
    public void A_course_with_no_place_is_in_no_state()
    {
        Assert.True(CoursePlace.Matches("Georgia Pines", null, null, "pines"));
        Assert.False(CoursePlace.Matches("Georgia Pines", null, "Georgia", ""));
    }

    [Fact]
    public void States_are_listed_once_in_order() =>
        Assert.Equal(new[] { "Alabama", "Missouri", "Scotland" },
                     CoursePlace.States(new[] { "Hollister, MO", "Moulton, AL", null, "Decatur, Alabama", "St Andrews, Scotland" }));
}
