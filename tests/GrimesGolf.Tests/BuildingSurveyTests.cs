using System.Globalization;
using GrimesGolf.Core.Course;
using Xunit;
using CourseDef = GrimesGolf.Core.Course.Course;

namespace GrimesGolf.Tests;

public sealed class BuildingSurveyTests : IDisposable
{
    private static CoursePack DeerRun => CourseLibrary.All.Single(e => e.Pack.Id == "deer-run").Pack;

    private readonly string _root = Path.Combine(Path.GetTempPath(), "grimes-buildings-" + Guid.NewGuid().ToString("N"));

    public BuildingSurveyTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static string Outline(GeoFrame frame, IEnumerable<P2> corners) =>
        string.Join(" ", corners.Select(p => string.Create(CultureInfo.InvariantCulture, $"{frame.Lat(p):F7},{frame.Lon(p):F7}")));

    private static P2[] Square(P2 at, double half) =>
        [at + new P2(-half, -half), at + new P2(half, -half), at + new P2(half, half), at + new P2(-half, half)];

    /// <summary>A spot in the rough beside the course's first hole: 60 wu to the side of its line, halfway down.</summary>
    private static P2 Beside(CourseDef course)
    {
        var h = course.Holes[0];
        var d = h.Pin - h.Tee;
        var side = new P2(-d.Z, d.X) * (1 / d.Length);
        foreach (double off in new[] { 60.0, -60, 80, -80, 100, -100 })
        {
            var p = h.Tee + d * 0.5 + side * off;
            if (h.LieAt(p) is Lie.Rough or Lie.DeepRough or Lie.OutOfBounds) return p;
        }
        throw new InvalidOperationException("No rough beside the first hole.");
    }

    /// <summary>A buildings.json with one house the lidar found, 12 wu square, in the rough beside the first hole.</summary>
    internal static string HouseBeside(CourseDef course, double eave, double top) =>
        $$"""{"format": 1, "lidar": "USGS 3DEP lidar TEST", "credit": "", "buildings": [{"from": "lidar", "outline": "{{Outline(course.Frame!.Value, Square(Beside(course), 6))}}", "eave": {{eave.ToString(CultureInfo.InvariantCulture)}}, "top": {{top.ToString(CultureInfo.InvariantCulture)}}, "heights": "lidar"}]}""";

    [Fact]
    public void ReadsBuildingsAndPassesOverOnesItCantRead()
    {
        var survey = BuildingSurvey.Parse("""
            {"format": 1, "lidar": "NOAA Digital Coast lidar noaa-1 (2020): x", "credit": "Lidar: NOAA", "buildings": [
            {"from": "osm", "outline": "34.0 -87.0 34.1", "eave": 3},
            {"from": "osm", "outline": "34.0000,-87.0000 34.0001,-87.0000 34.0001,-87.0001", "eave": 6.5, "top": 6.8, "heights": "lidar"},
            {"from": "osm", "outline": "34.0000,-87.0000 34.0001,-87.0000 34.0001,-87.0001", "eave": 9, "heights": "tags"},
            {"from": "lidar", "outline": "34.0000,-87.0000 34.0001,-87.0000 34.0001,-87.0001", "eave": 4, "top": 3, "heights": "lidar"},
            {"from": "osm", "outline": "34.0000,-87.0000 34.0001,-87.0000 34.0001,-87.0001"},
            {"from": "osm", "outline": "34.0000,-87.0000 34.0001,-87.0000"}
            ]}
            """);
        Assert.Equal("Lidar: NOAA", survey.Credit);
        Assert.Equal(4, survey.Buildings.Count);   // (the outline that isn't one, and the one of two points, are left out)
        var (flat, tagged, lidar, bare) = (survey.Buildings[0], survey.Buildings[1], survey.Buildings[2], survey.Buildings[3]);
        Assert.Equal(BuildingHeights.Lidar, flat.Heights);
        Assert.False(flat.FoundByLidar);
        Assert.Equal(BuildingHeights.Tags, tagged.Heights);
        Assert.Null(tagged.Top);
        Assert.True(lidar.FoundByLidar);
        Assert.Equal(4, lidar.Top);   // (a top below the eave is the eave)
        Assert.Equal(BuildingHeights.Guessed, bare.Heights);
        Assert.Equal((34.0001, -87.0001), flat.Outline[2]);
    }

    [Fact]
    public void ANewerFormatOrSomethingElseIsntRead()
    {
        Assert.Throws<InvalidDataException>(() => BuildingSurvey.Parse("""{"format": 2, "buildings": []}"""));
        Assert.Throws<InvalidDataException>(() => BuildingSurvey.Parse("""{"format": 1}"""));
        Assert.Throws<InvalidDataException>(() => BuildingSurvey.Parse("not json"));
    }

    [Fact]
    public void AFlatRoofIsOneWhoseTopIsNearItsEave()
    {
        var p = new Polygon(Square(new P2(0, 0), 5));
        Assert.True(new CourseBuilding(p, 4.0, 4.6, BuildingHeights.Lidar).FlatRoof);
        Assert.False(new CourseBuilding(p, 3.0, 6.0, BuildingHeights.Lidar).FlatRoof);
        Assert.False(new CourseBuilding(p, 3.0, null, BuildingHeights.Tags).FlatRoof);
        Assert.False(new CourseBuilding(p).FlatRoof);
    }

    [Fact]
    public void MappedBuildingsTakeTheirHeightsAndTheRestAreAddedNearTheCourse()
    {
        var course = DeerRun.Load();
        var frame = course.Frame!.Value;
        var hole = course.Holes[0];
        var beside = Beside(course);
        // The map's clubhouse (here, made up beside the first hole), as OsmCourse keeps it.
        var clubhouse = new CourseBuilding(new Polygon(Square(beside, 10)));
        var green = hole.Pin;
        // Two more spots in the rough near it, for a house OpenStreetMap maps and one only the lidar found.
        var rough = new[] { new P2(40, 0), new P2(-40, 0), new P2(0, 40), new P2(0, -40), new P2(40, 40), new P2(-40, -40), new P2(40, -40), new P2(-40, 40) }
            .Where(o => hole.LieAt(beside + o) is Lie.Rough or Lie.DeepRough or Lie.OutOfBounds).Take(2).ToList();
        Assert.Equal(2, rough.Count);
        string Entry(string from, IEnumerable<P2> corners, double eave, double top) =>
            $$"""{"from": "{{from}}", "outline": "{{Outline(frame, corners)}}", "eave": {{eave.ToString(CultureInfo.InvariantCulture)}}, "top": {{top.ToString(CultureInfo.InvariantCulture)}}, "heights": "lidar"}""";
        var survey = BuildingSurvey.Parse($$"""
            {"format": 1, "buildings": [
            {{Entry("osm", Square(beside + new P2(0.5, 0.3), 10), 4.5, 9.0)}},
            {{Entry("osm", Square(beside + rough[0], 6), 3.0, 6.0)}},
            {{Entry("lidar", Square(beside + rough[1], 6), 3.2, 5.5)}},
            {{Entry("lidar", Square(beside + new P2(2, 2), 4), 3.2, 5.5)}},
            {{Entry("lidar", Square(green, 3), 3.0, 4.0)}},
            {{Entry("osm", Square(course.Extent.Max + new P2(400, 400), 6), 3.0, 6.0)}}
            ]}
            """);
        var buildings = survey.Apply([clubhouse], frame, course.Extent.Expand(OsmCourse.BuildingMargin), hole);
        Assert.Equal(3, buildings.Count);
        // The clubhouse keeps its mapped footprint and takes the heights measured on it.
        Assert.Same(clubhouse.Footprint, buildings[0].Footprint);
        Assert.Equal((4.5, 9.0, BuildingHeights.Lidar), (buildings[0].Eave!.Value, buildings[0].Top!.Value, buildings[0].Heights));
        // One only the lidar found across a hole's line (a stand up the day it was flown) is left out too; a mapped one stays.
        var across = hole with { Tee = beside + rough[1] - new P2(30, 0), Pin = beside + rough[1] + new P2(30, 0), Route = null };
        Assert.Equal(2, survey.Apply([clubhouse], frame, course.Extent.Expand(OsmCourse.BuildingMargin), hole, [across]).Count);
        var pastTheMapped = hole with { Tee = beside + rough[0] - new P2(30, 0), Pin = beside + rough[0] + new P2(30, 0), Route = null };
        Assert.Contains(survey.Apply([clubhouse], frame, course.Extent.Expand(OsmCourse.BuildingMargin), hole, [pastTheMapped]), b => !b.FoundByLidar && b.Footprint.Centroid.DistanceTo(beside + rough[0]) < 0.5);
        // Then OpenStreetMap's house and the lidar's beside it; not the lidar's inside the clubhouse, the one on the
        // green (a mistake), nor the one far from the course.
        Assert.False(buildings[1].FoundByLidar);
        Assert.True(buildings[1].Footprint.Centroid.DistanceTo(beside + rough[0]) < 0.5);
        Assert.True(buildings[2].FoundByLidar);
        Assert.True(buildings[2].Footprint.Centroid.DistanceTo(beside + rough[1]) < 0.5);
    }

    [Fact]
    public void ACourseLoadsItsBuildingsAndTheyAreInTheFingerprint()
    {
        string folder = Path.Combine(_root, "test-course");
        Directory.CreateDirectory(folder);
        File.Copy(Path.Combine(DeerRun.Folder, CoursePack.MapFile), Path.Combine(folder, CoursePack.MapFile));
        File.WriteAllText(Path.Combine(folder, CoursePack.ManifestFile), """{"id":"test-course","name":"Deer Run","version":1}""");
        var without = CoursePack.Read(folder).Load();
        File.WriteAllText(Path.Combine(folder, BuildingSurvey.FileName), HouseBeside(without, eave: 3.0, top: 3.4));
        var with = CoursePack.Read(folder).Load();
        Assert.Equal(without.Buildings.Count + 1, with.Buildings.Count);
        var house = with.Buildings[^1];
        Assert.True(house.FlatRoof);
        Assert.InRange(house.Footprint.Area, 140, 150);   // 12 wu square
        // A ball comes off the house, so the course plays differently; its lies are the same.
        Assert.NotEqual(CourseFingerprint.Of(without), CourseFingerprint.Of(with));
        Assert.Equal(without.Holes[0].LieAt(house.Footprint.Centroid), with.Holes[0].LieAt(house.Footprint.Centroid));
        // No credit asked for: the course's credits are as they were.
        Assert.Equal(without.Credit, with.Credit);
        // NOAA's lidar asks for one: it's shown with the course's other credits (once).
        const string noaa = "Lidar: NOAA Office for Coastal Management, Digital Coast (dataset 6209, 2015)";
        File.WriteAllText(Path.Combine(folder, BuildingSurvey.FileName), HouseBeside(without, eave: 3.0, top: 3.4).Replace("\"credit\": \"\"", $"\"credit\": \"{noaa}\""));
        var credited = CoursePack.Read(folder).Load();
        Assert.Equal($"{without.Credit}\n{noaa}", credited.Credit);
        Assert.Contains(noaa, ShownCard.CreditOf(credited));
        // A file that can't be read leaves the course as it was.
        File.WriteAllText(Path.Combine(folder, BuildingSurvey.FileName), "{");
        Assert.Equal(without.Buildings.Count, CoursePack.Read(folder).Load().Buildings.Count);
    }
}
