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
}
