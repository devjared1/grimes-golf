using GrimesGolf.Core.Course;
using Xunit;

namespace GrimesGolf.Tests;

/// <summary>Islands in ponds (an island green), and keeping what stands on a course out of its water.</summary>
public class IslandTests
{
    private static Polygon Square(double x0, double z0, double x1, double z1) =>
        new(new[] { new P2(x0, z0), new P2(x1, z0), new P2(x1, z1), new P2(x0, z1) });

    [Fact]
    public void APointOnAnIslandIsNotInThePond()
    {
        var pond = Square(0, 0, 100, 100) with { Holes = new[] { Square(40, 40, 60, 60) } };
        Assert.True(pond.Contains(new P2(20, 20)));
        Assert.False(pond.Contains(new P2(50, 50)));
        Assert.False(pond.Contains(new P2(150, 50)));
        // Distance is to the nearest shore, the island's included: negative in the water, positive on land.
        Assert.Equal(10, pond.DistanceTo(new P2(50, 50)), 6);
        Assert.Equal(-5, pond.DistanceTo(new P2(50, 35)), 6);
        Assert.Equal(-20, pond.DistanceTo(new P2(20, 50)), 6);
    }

    // A hole running north over a pond about 110 by 110, with a green about 22 across in the middle of it.
    private const string Nodes = """
          <node id="1" lat="34.0000" lon="-87.0000"/>
          <node id="2" lat="34.0020" lon="-87.0000"/>
          <node id="10" lat="34.0015" lon="-87.0006"/>
          <node id="11" lat="34.0025" lon="-87.0006"/>
          <node id="12" lat="34.0025" lon="-86.9994"/>
          <node id="13" lat="34.0015" lon="-86.9994"/>
          <node id="20" lat="34.0018" lon="-87.0002"/>
          <node id="21" lat="34.0022" lon="-87.0002"/>
          <node id="22" lat="34.0022" lon="-86.9998"/>
          <node id="23" lat="34.0018" lon="-86.9998"/>
          <node id="30" lat="34.0019" lon="-87.0001"/>
          <node id="31" lat="34.0021" lon="-87.0001"/>
          <node id="32" lat="34.0021" lon="-86.9999"/>
          <node id="33" lat="34.0019" lon="-86.9999"/>
          <way id="100"><nd ref="1"/><nd ref="2"/><tag k="golf" v="hole"/><tag k="ref" v="1"/><tag k="par" v="3"/></way>
          <way id="300"><nd ref="30"/><nd ref="31"/><nd ref="32"/><nd ref="33"/><nd ref="30"/><tag k="golf" v="green"/></way>
        """;
    private const string PondRing = """<nd ref="10"/><nd ref="11"/><nd ref="12"/><nd ref="13"/><nd ref="10"/>""";
    private const string IslandWay = """<way id="201"><nd ref="20"/><nd ref="21"/><nd ref="22"/><nd ref="23"/><nd ref="20"/></way>""";

    private static Course Load(string body, IReadOnlyList<TreeSurvey.Tree>? trees = null) =>
        OsmCourse.Load(new MemoryStream(System.Text.Encoding.UTF8.GetBytes($"<osm>{Nodes}{body}</osm>")), trees: trees);

    private static string Pond(bool island) =>
        $"""<way id="200">{PondRing}</way>{IslandWay}<relation id="1"><member type="way" ref="200" role="outer"/>"""
        + (island ? """<member type="way" ref="201" role="inner"/>""" : "")
        + """<tag k="type" v="multipolygon"/><tag k="natural" v="water"/></relation>""";

    [Fact]
    public void A_footbridge_is_kept_only_where_the_landmarks_name_it_a_stone_bridge()
    {
        // Two footbridges over the pond; the landmarks name the one along its south side.
        string map = $"""
            <osm>{Nodes}{Pond(island: true)}
            <node id="40" lat="34.0016" lon="-87.0001"/><node id="41" lat="34.0016" lon="-86.9999"/>
            <node id="42" lat="34.0024" lon="-87.0001"/><node id="43" lat="34.0024" lon="-86.9999"/>
            <way id="400"><nd ref="40"/><nd ref="41"/><tag k="golf" v="path"/><tag k="highway" v="path"/><tag k="bridge" v="yes"/></way>
            <way id="401"><nd ref="42"/><nd ref="43"/><tag k="golf" v="path"/><tag k="highway" v="path"/><tag k="bridge" v="yes"/></way>
            </osm>
            """;
        Hole With(string? landmarks) => OsmCourse.Load(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(map)), null, null, shapeWater: true, null,
            landmarks: landmarks).Holes[0];
        Assert.Empty(With(null).Bridges);
        Assert.Empty(With("""{ "stoneBridges": [[34.0005, -87.0]] }""").Bridges);
        var hole = With("""{ "stoneBridges": [[34.0016, -87.0]] }""");
        var bridge = Assert.IsType<Strip>(Assert.Single(hole.Bridges));
        Assert.Equal(Lie.CartPath, hole.LieAt(OsmCourse.PointAt(bridge.Points, 9)));
    }

    [Fact]
    public void AnIslandGreenIsNotWater()
    {
        var hole = Load(Pond(island: true)).Holes[0];
        Assert.Equal(Lie.Green, hole.LieAt(hole.Pin));
        // The grass round the green is the island too; past its shore it's the pond.
        Assert.NotEqual(Lie.Water, hole.LieAt(hole.Pin + new P2(18, 0)));
        Assert.Equal(Lie.Water, hole.LieAt(hole.Pin + new P2(40, 0)));
        Assert.Equal(Lie.Water, hole.LieAt(hole.Pin + new P2(-40, 0)));
    }

    [Fact]
    public void AGreenDrawnOnAPondIsAnIslandEvenIfNoneIsMapped()
    {
        var mapped = Load(Pond(island: true));
        var hole = Load(Pond(island: false)).Holes[0];
        Assert.Equal(Lie.Green, hole.LieAt(hole.Pin));
        Assert.Equal(Lie.Water, hole.LieAt(hole.Pin + new P2(18, 0)));
        // (The two play differently, so two PCs with one each mustn't think they have the same course.)
        Assert.NotEqual(CourseFingerprint.Of(mapped), CourseFingerprint.Of(Load(Pond(island: false))));
    }

    [Fact]
    public void NoSurveyedTreeStandsInWater()
    {
        // One on the island, one in the pond north of it, one on dry land by the tee's side.
        var trees = new TreeSurvey.Tree[]
        {
            new(34.00217, -87.0000, 12, 6, default), new(34.0024, -87.0000, 12, 6, default), new(34.0005, -87.0010, 12, 6, default),
        };
        var course = Load(Pond(island: true), trees);
        Assert.Equal(2, course.Trees!.Count);
        Assert.All(course.Trees!, t => Assert.NotEqual(Lie.Water, course.Holes[0].LieAt(t.At)));
    }

    [Fact]
    public void AWaterwayLineIsNeverWiderThanARiver()
    {
        const string canal = """<way id="500"><nd ref="10"/><nd ref="13"/><tag k="waterway" v="canal"/><tag k="width" v="200"/></way>""";
        var strip = Assert.IsType<Strip>(Assert.Single(Load(canal).Holes[0].Water));
        Assert.Equal(OsmCourse.MaxWaterwayWidth, strip.Width);
    }
}
