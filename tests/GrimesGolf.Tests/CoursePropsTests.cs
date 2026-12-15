using GrimesGolf.Core.Course;
using Xunit;

namespace GrimesGolf.Tests;

public class CoursePropsTests
{
    private static Hole Hole(params Shape[] paths)
    {
        var fairway = new Strip(new[] { new P2(60, 0), new P2(330, 0) }, 32);
        var green = new Ellipse(new P2(350, 0), 12, 10);
        return new Hole(1, "Test", 4, new P2(0, 0), new P2(350, 0), new P2(230, 0),
            new Shape[] { fairway }, new Shape[] { green }, Array.Empty<Shape>(), Array.Empty<Shape>(),
            new Bounds(new P2(-60, -90), new P2(420, 90))) { CartPaths = paths };
    }

    [Fact]
    public void FurnitureStandsOnGrassBesideTheTeeAndOffTheLine()
    {
        var hole = Hole();
        var f = CourseProps.BesideTee(hole);
        Assert.NotNull(f);
        foreach (var p in new[] { f!.Value.Bench, f.Value.Washer })
        {
            Assert.True(Math.Abs(p.Z) >= CourseProps.ClearOfLine, "off the line of play");
            Assert.True(p.X <= 3, "not out in front of the tee");
            Assert.True(p.DistanceTo(hole.Tee) < 20, "by the tee");
            Assert.Contains(hole.LieAt(p), new[] { Lie.Rough, Lie.DeepRough });
        }
    }

    [Fact]
    public void BenchFacesTheTee()
    {
        var f = CourseProps.BesideTee(Hole())!.Value;
        var look = new P2(Math.Cos(f.Facing), Math.Sin(f.Facing));
        var toTee = new P2(0, 0) - f.Bench;
        Assert.True(look.X * toTee.X + look.Z * toTee.Z > 0);
        Assert.True(Math.Abs(look.X) < 0.01, "square to the line of play");
    }

    [Fact]
    public void FurnitureGoesOnTheCartPathSideButNotOnThePath()
    {
        var path = new Strip(new[] { new P2(-40, 13), new P2(200, 13) }, 2.5);
        var hole = Hole(path);
        var f = CourseProps.BesideTee(hole)!.Value;
        Assert.True(f.Bench.Z > 0);
        Assert.NotEqual(Lie.CartPath, hole.LieAt(f.Bench));
        Assert.NotEqual(Lie.CartPath, hole.LieAt(f.Washer));
    }

    [Fact]
    public void NoFurnitureWhereThereIsNoGrassForIt()
    {
        // A tee on an island of concrete.
        var slab = new Polygon(new[] { new P2(-40, -40), new P2(40, -40), new P2(40, 40), new P2(-40, 40) });
        Assert.Null(CourseProps.BesideTee(Hole(slab)));
    }

    [Fact]
    public void ImporterKeepsBuildingFootprintsAndTheyAreInTheFingerprint()
    {
        const string nodes = """
              <node id="1" lat="34.0000" lon="-87.0000"/>
              <node id="2" lat="34.0030" lon="-87.0000"/>
              <node id="20" lat="34.0001" lon="-87.0006"/>
              <node id="21" lat="34.0003" lon="-87.0006"/>
              <node id="22" lat="34.0003" lon="-87.0003"/>
              <node id="23" lat="34.0001" lon="-87.0003"/>
              <way id="100"><nd ref="1"/><nd ref="2"/><tag k="golf" v="hole"/><tag k="ref" v="1"/><tag k="par" v="4"/></way>
            """;
        const string building = """<way id="400"><nd ref="20"/><nd ref="21"/><nd ref="22"/><nd ref="23"/><nd ref="20"/><tag k="building" v="yes"/></way>""";
        Course Load(string body) => OsmCourse.Load(new MemoryStream(System.Text.Encoding.UTF8.GetBytes($"<osm>{nodes}{body}</osm>")));
        var with = Load(building);
        var without = Load("");
        var footprint = Assert.Single(with.Buildings).Footprint;
        Assert.Equal(4, footprint.Points.Count);
        Assert.InRange(footprint.Box.Max.X - footprint.Box.Min.X, 20, 25);   // 0.0002 degrees of latitude
        Assert.Empty(without.Buildings);
        // A ball comes off a building, so a course with one plays differently (the lie under it is the same).
        Assert.NotEqual(CourseFingerprint.Of(without), CourseFingerprint.Of(with));
        Assert.Equal(without.Holes[0].LieAt(footprint.Centroid), with.Holes[0].LieAt(footprint.Centroid));
    }
}
