using System.IO.Compression;
using System.Text;
using GrimesGolf.Core.Course;
using Xunit;

namespace GrimesGolf.Tests;

/// <summary>
/// The trees that stand once a course is loaded (<see cref="Course.StandingTrees"/>): none the lidar made of a roof or
/// a grandstand, and the palms under the canopy it couldn't see.
/// </summary>
public sealed class StandingTreesTests
{
    private static readonly Hole Hole = new(1, "Test", 4, Tee: new P2(-500, 0), Pin: new P2(-200, 0), TeeAim: new P2(-300, 0),
        Fairways: [new Strip([new P2(-450, 0), new P2(-220, 0)], 40)], Greens: [new Ellipse(new P2(-200, 0), 12, 12)],
        Bunkers: [], Water: [], Bounds: new Bounds(new P2(-600, -100), new P2(400, 400)));

    private static Polygon Box(double x, double z, double half) =>
        new([new P2(x - half, z - half), new P2(x + half, z - half), new P2(x + half, z + half), new P2(x - half, z + half)]);

    private static CourseTree Tree(double x, double z, double height = 18, double crown = 6) => new(new P2(x, z), height, crown, TreeKind.Dense, Conifer: false);

    /// <summary>A wood of broad trees every 10 wu, well away from the hole.</summary>
    private static List<CourseTree> Wood() =>
        (from i in Enumerable.Range(0, 40) from j in Enumerable.Range(0, 30) select Tree(i * 10.13, 60 + j * 10.07)).ToList();

    private static Course Played(IReadOnlyList<CourseTree> trees, Region region = Region.Southeast) =>
        new("Test", [Hole]) { SharedLayout = true, Region = region, Trees = trees };

    [Fact]
    public void NoTreeStandsInABuilding()
    {
        var trees = new[] { Tree(100, 100), Tree(109, 100), Tree(111, 100), Tree(150, 100) };
        var course = Played(trees) with { Buildings = [new CourseBuilding(Box(100, 100, 10))] };
        Assert.Equal([trees[2], trees[3]], course.StandingTrees);   // (a crown over the eaves is a tree beside a house)
        Assert.True(course.TreesChangedAtLoad);
    }

    [Fact]
    public void NoTreeStandsInAGrandstandButOneBesideItDoes()
    {
        var marks = new CourseLandmarks([], []) { Props = [new LandmarkProp("grandstand", new P2(100, 100), 90, 400)] };
        var (fwd, right) = PropShapes.Footprint(LandmarkProps.Place(marks.Props)[0]);
        double clear = Math.Sqrt(fwd * fwd + right * right) + 4;
        var course = Played([Tree(100, 100), Tree(100 + clear, 100), Tree(100, 100 + clear)]) with { Landmarks = marks };
        Assert.Equal(2, course.StandingTrees!.Count);
        Assert.DoesNotContain(course.StandingTrees, t => t.At == new P2(100, 100));
    }

    [Fact]
    public void ARopeLineClearsNoTrees()
    {
        var marks = new CourseLandmarks([], []) { Props = [new LandmarkProp("rope-line", new P2(100, 100))] };
        Assert.Single((Played([Tree(100, 100)]) with { Landmarks = marks }).StandingTrees!);
    }

    [Fact]
    public void ARoundOnSomeHolesChecksTheTreesThatStandToo()
    {
        var course = Played([Tree(100, 100), Tree(150, 100)]) with { Holes = [Hole, Hole with { Number = 2 }] };
        // A named tree isn't in the survey: only the trees that stand show it.
        var marked = course with { Landmarks = new CourseLandmarks([], []) { Trees = [new LandmarkTree("live-oak", new P2(200, 100), 15)] } };
        Assert.NotEqual(CourseFingerprint.Of(course, [Hole]), CourseFingerprint.Of(marked, [Hole]));
        Assert.NotEqual(CourseFingerprint.Of(course), CourseFingerprint.Of(course, [Hole]));
        Assert.Equal(CourseFingerprint.Of(marked), CourseFingerprint.Of(marked, marked.Holes));
    }

    [Fact]
    public void OnlyACourseWhoseTreesChangeGetsANewFingerprint()
    {
        var plain = Played([Tree(100, 100), Tree(150, 100)]);
        Assert.False(plain.TreesChangedAtLoad);
        string surveyOnly = CourseFingerprint.Of(plain.Holes, plain.Terrain, plain.Trees);
        Assert.Equal(surveyOnly, CourseFingerprint.Of(plain));
        // The building alone changes the fingerprint (a ball comes off it); taking a tree from in it does so again.
        CourseBuilding[] beside = [new CourseBuilding(Box(200, 100, 10))], over = [new CourseBuilding(Box(150, 100, 10))];
        Assert.Equal(CourseFingerprint.Of(plain.Holes, plain.Terrain, plain.Trees, null, beside), CourseFingerprint.Of(plain with { Buildings = beside }));
        Assert.NotEqual(CourseFingerprint.Of(plain.Holes, plain.Terrain, plain.Trees, null, over), CourseFingerprint.Of(plain with { Buildings = over }));
    }

    [Fact]
    public void PalmsGrowUnderTheLowcountrysCanopyAndNowhereElse()
    {
        var wood = Wood();
        foreach (var region in Enum.GetValues<Region>().Where(r => r != Region.Lowcountry))
        {
            Assert.Equal(wood, Played(wood, region).StandingTrees);
            Assert.False(Played(wood, region).TreesChangedAtLoad);
        }
        var course = Played(wood, Region.Lowcountry);
        var palms = course.StandingTrees!.Where(t => t.Understory).ToList();
        Assert.InRange(palms.Count, wood.Count * 0.25, wood.Count * 0.4);
        Assert.Equal(wood.Count + palms.Count, course.StandingTrees!.Count);
        Assert.All(palms, p =>
        {
            Assert.Equal(TreeForm.Palm, TreeShape.FormOf(p, Region.Lowcountry));
            Assert.InRange(p.Height, Understory.Shortest, Understory.Tallest);
            Assert.Contains(wood, t => t.At.DistanceTo(p.At) < t.Crown);   // under a tree's crown
            Assert.All(wood, t => Assert.True(t.At.DistanceTo(p.At) >= 1.8));
        });
        // The same on every copy of the game.
        Assert.Equal(course.StandingTrees, Played(Wood(), Region.Lowcountry).StandingTrees);
        Assert.NotEqual(CourseFingerprint.Of(course.Holes, null, wood), CourseFingerprint.Of(course));
    }

    [Fact]
    public void NoPalmIsAddedOnAFairwayOrByATee()
    {
        // The same wood, laid over the hole.
        var wood = Wood().Select(t => t with { At = new P2(t.At.X - 560, t.At.Z - 200) }).ToList();
        var palms = Played(wood, Region.Lowcountry).StandingTrees!.Where(t => t.Understory).ToList();
        Assert.NotEmpty(palms);
        Assert.All(palms, p =>
        {
            Assert.False(Hole.LieAt(p.At) is Lie.Fairway or Lie.Fringe or Lie.Green or Lie.Tee);
            Assert.False(Course.ClearedAroundTee(Hole, p.At));
        });
    }

    [Theory]
    [InlineData("# Trees estimated from ESA WorldCover 2021 tree cover (10 m, CC BY 4.0). Credit: ESA WorldCover project 2021 (CC BY 4.0).", "ESA WorldCover project 2021 (CC BY 4.0)")]
    [InlineData("# Trees from USGS 3DEP lidar (public domain). Credit: U.S. Geological Survey.", null)]
    [InlineData("# Trees.", null)]
    public void ASurveyShowsTheCreditItsLicenseAsksFor(string comment, string? credit)
    {
        using var file = new MemoryStream();
        using (var gz = new GZipStream(file, CompressionLevel.Fastest, leaveOpen: true))
            gz.Write(Encoding.UTF8.GetBytes(comment + "\nlat,lon,height_m,crown_m,cluster,kind\n35,-80,10,3,0,single\n"));
        file.Position = 0;
        Assert.Equal(credit, TreeSurvey.CreditOf(file));
    }

    [Fact]
    public void ThePacksSpeciesHaveBelievableHeights()
    {
        string folder = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(folder, "src", "GrimesGolf.Godot", "scenery", "trees"))) folder = Path.GetDirectoryName(folder)!;
        folder = Path.Combine(folder, "src", "GrimesGolf.Godot", "scenery", "trees");
        var southeast = TreeCatalog.Parse(File.ReadAllText(Path.Combine(folder, "trees-southeast", "trees.json")))!;
        Assert.All(southeast.Species, s => Assert.InRange(s.MaxHeight, 15, 60));
        var coastal = TreeCatalog.Parse(File.ReadAllText(Path.Combine(folder, "trees-coastal-south", "trees.json")))!;
        Assert.Equal("bald-cypress", Assert.Single(coastal.Species, s => s.Wet).Id);
    }
}
