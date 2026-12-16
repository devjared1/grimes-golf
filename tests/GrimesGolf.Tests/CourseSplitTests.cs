using System.Globalization;
using System.Text;
using GrimesGolf.Core.Course;
using Xunit;

namespace GrimesGolf.Tests;

/// <summary>A club's two courses mapped as one (36 holes) play as two 18-hole courses (<see cref="OsmCourse"/>'s layouts).</summary>
public class CourseSplitTests
{
    /// <summary>
    /// A map of hole lines, each running north with the next tee just past its green: <paramref name="holes"/> gives each
    /// line's number and which of two columns it's in (the west one, or one 1.8 km east of it), and its place up the column.
    /// </summary>
    private static MemoryStream Map(IEnumerable<(int Ref, bool East, int Place)> holes) => Map(holes.Select(h => (h.Ref, h.East, h.Place, "")));

    /// <summary>The same, each line with a name ("" = none).</summary>
    private static MemoryStream Map(IEnumerable<(int Ref, bool East, int Place, string Name)> holes)
    {
        var osm = new StringBuilder("<osm>");
        long id = 1;
        foreach (var (number, east, place, name) in holes)
        {
            string lon = (east ? -86.98 : -87.0).ToString(CultureInfo.InvariantCulture);
            string Lat(double v) => v.ToString("0.0000", CultureInfo.InvariantCulture);
            osm.Append($"<node id=\"{id}\" lat=\"{Lat(34 + place * 0.004)}\" lon=\"{lon}\"/>");
            osm.Append($"<node id=\"{id + 1}\" lat=\"{Lat(34 + place * 0.004 + 0.003)}\" lon=\"{lon}\"/>");
            osm.Append($"<way id=\"{1000 + id}\"><nd ref=\"{id}\"/><nd ref=\"{id + 1}\"/><tag k=\"golf\" v=\"hole\"/><tag k=\"ref\" v=\"{number}\"/><tag k=\"par\" v=\"4\"/>{(name == "" ? "" : $"<tag k=\"name\" v=\"{name}\"/>")}</way>");
            id += 2;
        }
        return new MemoryStream(Encoding.UTF8.GetBytes(osm.Append("</osm>").ToString()));
    }

    private static bool East(Hole h) => h.Tee.Z > 0;

    [Fact]
    public void HolesNumberedOneToThirtySixAreTwoCourses()
    {
        var holes = Enumerable.Range(1, 36).Select(n => (n, n > 18, (n - 1) % 18)).ToList();
        var all = OsmCourse.Load(Map(holes));
        Assert.Equal(36, all.Holes.Count);
        Assert.Equal(new[] { "Holes 1-18", "Holes 19-36" }, all.Layouts);

        var first = OsmCourse.Load(Map(holes), part: 1);
        var second = OsmCourse.Load(Map(holes), part: 2);
        Assert.Equal(Enumerable.Range(1, 18), first.Holes.Select(h => h.Number));
        Assert.Equal(Enumerable.Range(1, 18), second.Holes.Select(h => h.Number));   // (19 to 36, numbered from 1)
        Assert.All(first.Holes, h => Assert.False(East(h)));
        Assert.All(second.Holes, h => Assert.True(East(h)));
        // The other course's holes are still on the ground: the whole map is there either way.
        Assert.Equal(all.Extent, second.Extent);
    }

    [Fact]
    public void HolesNumberedOneToEighteenTwiceAreTwoCoursesByTheWalkBetweenThem()
    {
        // Mapped in no order: which of a number's two lines comes first in the map changes from hole to hole.
        var holes = Enumerable.Range(1, 18).SelectMany(n => n % 3 == 0
            ? new[] { (n, true, n - 1), (n, false, n - 1) }
            : new[] { (n, false, n - 1), (n, true, n - 1) }).ToList();
        var all = OsmCourse.Load(Map(holes));
        Assert.Equal(new[] { "Course 1", "Course 2" }, all.Layouts);

        var first = OsmCourse.Load(Map(holes), part: 1);
        var second = OsmCourse.Load(Map(holes), part: 2);
        Assert.Equal(Enumerable.Range(1, 18), first.Holes.Select(h => h.Number));
        Assert.Equal(Enumerable.Range(1, 18), second.Holes.Select(h => h.Number));
        // Each is one column all the way round, and they're not the same one.
        Assert.Single(first.Holes.Select(East).Distinct());
        Assert.Single(second.Holes.Select(East).Distinct());
        Assert.NotEqual(East(first.Holes[0]), East(second.Holes[0]));
        Assert.False(East(first.Holes[0]));   // (course 1 is the one whose first hole is first in the map)
    }

    [Fact]
    public void HolesThatNameTheirCourseAreThatCourseWhateverTheWalk()
    {
        // Two courses that cross from column to column at every hole: by the walk alone each column would be a course.
        var holes = Enumerable.Range(1, 18).SelectMany(n => new[]
        {
            (n, n % 2 == 0, n - 1, $"Stadium Hole {n}"),
            (n, n % 2 == 1, n - 1, n == 7 ? "" : $"Valley - {n}"),   // (one hole of it has no name)
        }).ToList();
        Assert.Equal(new[] { "Stadium", "Valley" }, OsmCourse.Load(Map(holes)).Layouts);
        var stadium = OsmCourse.Load(Map(holes), part: 1);
        Assert.All(stadium.Holes, h => Assert.StartsWith("Stadium", h.Name));
        Assert.All(stadium.Holes, h => Assert.Equal(h.Number % 2 == 0, East(h)));
        Assert.Equal(17, OsmCourse.Load(Map(holes), part: 2).Holes.Count(h => h.Name.StartsWith("Valley")));
    }

    [Fact]
    public void AHolesOwnNameSaysNothingOfItsCourse()
    {
        var holes = Enumerable.Range(1, 18).SelectMany(n => new[] { (n, false, n - 1, $"Gotcha {n * 7}"), (n, true, n - 1, n == 7 ? "Lucky 7" : $"Hole {n}") }).ToList();
        Assert.Equal(new[] { "Course 1", "Course 2" }, OsmCourse.Load(Map(holes)).Layouts);
    }

    [Fact]
    public void AShortCourseOfNamedHolesIsNotCarriedOnRoundItsNeighbor()
    {
        // Two 18s with no names a column apart, and beside the west one's front nine (nearer than its own holes are to
        // each other) nine holes of a named par-3 course, numbered 1 to 9 as well.
        var holes = Enumerable.Range(1, 18).SelectMany(n => new[] { (n, false, n - 1, ""), (n, true, n - 1, "") })
            .Concat(Enumerable.Range(1, 9).Select(n => (n, false, n, "Bootlegger"))).ToList();
        var all = OsmCourse.Load(Map(holes));
        Assert.Equal(new[] { "Course 1", "Course 2" }, all.Layouts);
        foreach (int part in new[] { 1, 2 })
            Assert.All(OsmCourse.Load(Map(holes), part: part).Holes, h => Assert.Equal("", h.Name));
    }

    [Fact]
    public void FiftyFourHolesAreThreeCourses()
    {
        var holes = Enumerable.Range(1, 54).Select(n => (n, n > 18 && n <= 36, (n - 1) % 18 + (n > 36 ? 20 : 0))).ToList();
        Assert.Equal(new[] { "Holes 1-18", "Holes 19-36", "Holes 37-54" }, OsmCourse.Load(Map(holes)).Layouts);
        Assert.Equal(18, OsmCourse.Load(Map(holes), part: 3).Holes.Count);
    }

    [Fact]
    public void ACourseThatIsOneCourseIsNotSplit()
    {
        var eighteen = Enumerable.Range(1, 18).Select(n => (n, false, n - 1)).ToList();
        Assert.Empty(OsmCourse.Load(Map(eighteen)).Layouts);
        // Three nines: not two 18s.
        var twentySeven = Enumerable.Range(1, 27).Select(n => (n, n > 18, (n - 1) % 18)).ToList();
        var course = OsmCourse.Load(Map(twentySeven));
        Assert.Empty(course.Layouts);
        Assert.Equal(27, course.Holes.Count);
        Assert.Throws<InvalidDataException>(() => OsmCourse.Load(Map(twentySeven), part: 2));
    }

    [Fact]
    public void ACourseFolderPlaysItsPartOfTheMap()
    {
        string folder = Path.Combine(Path.GetTempPath(), "grimes-split-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var holes = Enumerable.Range(1, 36).Select(n => (n, n > 18, (n - 1) % 18)).ToList();
            File.WriteAllBytes(Path.Combine(folder, CoursePack.MapFile), Map(holes).ToArray());
            File.WriteAllText(Path.Combine(folder, CoursePack.ManifestFile),
                """{ "id": "twin-pines-2", "name": "Twin Pines", "place": "Moulton, AL", "version": 1, "part": 2, "layout": "Holes 19-36" }""");
            var pack = CoursePack.Read(folder);
            Assert.Equal("Twin Pines: Holes 19-36 (Moulton, AL)", pack.Title);
            var course = pack.Load();
            Assert.Equal(18, course.Holes.Count);
            Assert.All(course.Holes, h => Assert.True(East(h)));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }
}
