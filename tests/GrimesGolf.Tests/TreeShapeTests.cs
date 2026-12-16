using GrimesGolf.Core;
using GrimesGolf.Core.Course;
using Xunit;

namespace GrimesGolf.Tests;

/// <summary>A ball meets a tree only where the tree is drawn (<see cref="TreeShape"/>), and only trees that are drawn.</summary>
public class TreeShapeTests
{
    /// <summary>A tall, slender tree (20 wu, crown 4 wu) somewhere it's drawn as a conifer.</summary>
    private static CourseTree Pine()
    {
        for (int i = 0; ; i++)
        {
            var t = new CourseTree(new P2(100, i * 0.37), 20, 4, TreeKind.Dense);
            if (TreeShape.IsConifer(t)) return t;
        }
    }

    /// <summary>A level flight from x = 0 to 200 wu, <paramref name="side"/> wu to the side of the line, at this height.</summary>
    private static FlightPoint[] Level(double side, double height) =>
        Enumerable.Range(0, 41).Select(i => new FlightPoint(i * 0.1, i * 5.0, height, side)).ToArray();

    [Fact]
    public void A_ball_passing_close_to_a_pines_narrow_top_gets_by()
    {
        var pine = Pine();
        var field = new TreeField(new[] { pine }, null);
        // 14 wu up the tree is drawn about 1.3 wu wide; the old crown shape reached nearly 4 wu there.
        double up = 14 - TreeShape.Sunk;
        Assert.InRange(TreeShape.CrownRadiusAt(pine, true, TreeShape.Width(pine, true), 14), 1, 1.6);
        var path = Level(pine.At.Z + 2.5, up);
        for (int seed = 0; seed < 200; seed++)
            Assert.Null(field.FirstContact(path, new P2(0, 0), new Random(seed)));
    }

    [Fact]
    public void A_ball_through_a_pines_needles_can_still_be_caught()
    {
        var pine = Pine();
        var field = new TreeField(new[] { pine }, null);
        var path = Level(pine.At.Z + 0.6, 8);   // low in the crown, where it's widest
        int caught = Enumerable.Range(0, 200).Count(seed => field.FirstContact(path, new P2(0, 0), new Random(seed)) != null);
        Assert.True(caught > 20, $"Caught {caught} of 200");
    }

    [Fact]
    public void The_same_tree_is_the_same_kind_every_time()
    {
        var t = new CourseTree(new P2(123.456, -78.9), 15, 4, TreeKind.Single);
        bool first = TreeShape.IsConifer(t);
        for (int i = 0; i < 10; i++) Assert.Equal(first, TreeShape.IsConifer(t));
    }

    /// <summary>A palm-sized tree (12 wu, crown 3 wu) somewhere in the Lowcountry that's drawn as a palm.</summary>
    private static CourseTree Palm()
    {
        for (int i = 0; ; i++)
        {
            var t = new CourseTree(new P2(100, i * 0.37), 12, 3, TreeKind.Single);
            if (TreeShape.FormOf(t, Region.Lowcountry) == TreeForm.Palm) return t;
        }
    }

    [Fact]
    public void A_palm_is_a_bare_trunk_under_a_small_crown()
    {
        var palm = Palm();
        var field = new TreeField(new[] { palm }, null, Region.Lowcountry);
        double width = TreeShape.Width(palm, TreeForm.Palm);
        // Halfway up, a step off the trunk, a ball gets by every time: an oak this size would have its crown there.
        Assert.Equal(0, TreeShape.CrownRadiusAt(palm, TreeForm.Palm, width, 6));
        Assert.True(TreeShape.CrownRadiusAt(palm, TreeForm.Broadleaf, TreeShape.Width(palm, TreeForm.Broadleaf), 6) > 2);
        for (int seed = 0; seed < 200; seed++)
            Assert.Null(field.FirstContact(Level(palm.At.Z + 1.0, 6 - TreeShape.Sunk), new P2(0, 0), new Random(seed)));
        // The trunk itself stops it.
        var trunk = field.FirstContact(Level(palm.At.Z, 4), new P2(0, 0), new Random(1));
        Assert.True(trunk is { Trunk: true });
        // Through the fronds at the top, it's sometimes caught.
        double heart = palm.Height * TreeShape.PalmMiddle - TreeShape.Sunk;
        int caught = Enumerable.Range(0, 200).Count(seed => field.FirstContact(Level(palm.At.Z + 0.5, heart), new P2(0, 0), new Random(seed)) != null);
        Assert.True(caught > 20, $"Caught {caught} of 200");
        // And the crown is small: well short of how wide the survey measured it, it's open air.
        Assert.InRange(TreeShape.CrownRadiusAt(palm, TreeForm.Palm, width, palm.Height * TreeShape.PalmMiddle), 2.9, 3.1);
    }

    [Fact]
    public void Palms_grow_only_where_palms_grow()
    {
        int palms = 0, could = 0;
        for (int i = 0; i < 2000; i++)
        {
            var t = new CourseTree(new P2(i * 3.1, i * 1.7), 6 + i % 12, 2 + i % 3, TreeKind.Single);
            // Outside the palms' regions every tree is the shape it was before palms.
            foreach (var r in new[] { Region.Southeast, Region.California, Region.Northeast, Region.Boreal, Region.Mountain })
                Assert.Equal(TreeShape.IsConifer(t) ? TreeForm.Conifer : TreeForm.Broadleaf, TreeShape.FormOf(t, r));
            if (!TreeShape.CouldBePalm(t)) continue;
            could++;
            if (TreeShape.FormOf(t, Region.Lowcountry) == TreeForm.Palm) palms++;
        }
        double share = TreeShape.PalmShare(Region.Lowcountry);
        Assert.InRange(palms, could * (share - 0.1), could * (share + 0.1));
    }

    /// <summary>A saguaro-sized tree (9 wu, arms 2 wu out) somewhere in the desert that's drawn as a column.</summary>
    private static CourseTree Saguaro()
    {
        for (int i = 0; ; i++)
        {
            var t = new CourseTree(new P2(100, i * 0.37), 9, 2, TreeKind.Single);
            if (TreeShape.FormOf(t, Region.Desert) == TreeForm.Column) return t;
        }
    }

    [Fact]
    public void A_saguaro_is_solid_to_its_top_with_air_between_its_arms()
    {
        var saguaro = Saguaro();
        var field = new TreeField(new[] { saguaro }, null, Region.Desert);
        // Its stem stops a ball at any height, every time, where a broadleaf's would only be a trunk under the crown.
        foreach (double up in new[] { 1.0, 4.0, 8.0 })
            for (int seed = 0; seed < 50; seed++)
                Assert.True(field.FirstContact(Level(saguaro.At.Z, up), new P2(0, 0), new Random(seed)) is { Trunk: true });
        // Below the arms, a step off the stem, it's open air.
        for (int seed = 0; seed < 100; seed++)
            Assert.Null(field.FirstContact(Level(saguaro.At.Z + 1.2, 1), new P2(0, 0), new Random(seed)));
        // Among the arms a ball sometimes hits one, and comes off it as off a trunk, but mostly gets by.
        var hits = Enumerable.Range(0, 400).Select(seed => field.FirstContact(Level(saguaro.At.Z + 1.2, 5), new P2(0, 0), new Random(seed))).ToList();
        int caught = hits.Count(h => h != null);
        Assert.InRange(caught, 20, 200);
        Assert.All(hits.Where(h => h != null), h => Assert.True(h!.Value.Trunk));
        // And past the arms' reach nothing is there.
        for (int seed = 0; seed < 100; seed++)
            Assert.Null(field.FirstContact(Level(saguaro.At.Z + 2.6, 5), new P2(0, 0), new Random(seed)));
    }

    [Fact]
    public void Columns_grow_only_in_the_desert_and_only_their_size()
    {
        int columns = 0, could = 0;
        for (int i = 0; i < 4000; i++)
        {
            var t = new CourseTree(new P2(i * 3.1, i * 1.7), 2 + i % 20, 0.5 + i % 5, TreeKind.Single);
            foreach (var r in Enum.GetValues<Region>().Where(r => r != Region.Desert))
                Assert.NotEqual(TreeForm.Column, TreeShape.FormOf(t, r));
            var form = TreeShape.FormOf(t, Region.Desert);
            if (!TreeShape.CouldBeColumn(t)) { Assert.NotEqual(TreeForm.Column, form); continue; }
            if (form == TreeForm.Palm) continue;
            could++;
            if (form == TreeForm.Column) columns++;
        }
        double share = TreeShape.ColumnShare(Region.Desert);
        Assert.InRange(columns, could * (share - 0.1), could * (share + 0.1));
        // A tree the landmarks name is a column wherever it stands.
        foreach (string species in new[] { "saguaro", "joshua-tree" })
            Assert.Equal(TreeForm.Column, TreeShape.FormOf(new CourseTree(new P2(5, 5), 8, 2, TreeKind.Single, Species: species), Region.Southeast));
    }

    [Theory]
    [InlineData(33.59, -111.69, TreeForms.None)]                         // We-Ko-Pa: saguaros
    [InlineData(36.13, -115.16, TreeForms.None)]                         // Las Vegas: Joshua trees
    [InlineData(37.16, -113.44, TreeForms.None)]                         // St. George, Utah: the same
    [InlineData(32.41, -106.77, TreeForms.Column)]                       // Las Cruces: planted palms, but neither of those
    [InlineData(35.70, -106.07, TreeForms.Column | TreeForms.Palm)]      // Santa Fe
    [InlineData(36.76, -108.17, TreeForms.Column | TreeForms.Palm)]      // Farmington
    public void The_deserts_own_trees_stand_only_where_they_grow(double lat, double lon, TreeForms lacks)
    {
        Assert.Equal(lacks, TreeShape.LackingAt(Region.Desert, lat, lon));
        Assert.Equal(TreeForms.None, TreeShape.LackingAt(Region.Tropical, lat, lon));
        for (int i = 0; i < 1000; i++)
        {
            var t = new CourseTree(new P2(i * 3.1, i * 1.7), 9, 2, TreeKind.Single);
            var (anywhere, here) = (TreeShape.FormOf(t, Region.Desert), TreeShape.FormOf(t with { Lacks = lacks }, Region.Desert));
            if (lacks.HasFlag(TreeForms.Column)) Assert.NotEqual(TreeForm.Column, here);
            if (lacks.HasFlag(TreeForms.Palm)) Assert.NotEqual(TreeForm.Palm, here);
            if (lacks == TreeForms.None) Assert.Equal(anywhere, here);
        }
    }

    [Fact]
    public void A_desert_courses_fingerprint_says_which_trees_are_palms_and_columns()
    {
        var hole = new Hole(1, "Open", 4, Tee: new P2(0, 0), Pin: new P2(300, 0), TeeAim: new P2(200, 0),
            Fairways: Array.Empty<Shape>(), Greens: new[] { new Ellipse(new P2(300, 0), 15, 15) },
            Bunkers: Array.Empty<Shape>(), Water: Array.Empty<Shape>(), Bounds: new Bounds(new P2(-100, -100), new P2(400, 100)));
        string Print(Region region, params CourseTree[] trees) => CourseFingerprint.Of(new[] { hole }, null, trees, region: region);
        var saguaro = Saguaro();
        Assert.NotEqual(Print(Region.Southeast, saguaro), Print(Region.Desert, saguaro));
        // One whose trees are the form they were, and one anywhere else, keeps the fingerprint it had.
        var broad = new CourseTree(new P2(50, 50), 8, 5, TreeKind.Single, Conifer: false);
        Assert.Equal(Print(Region.Southeast, broad), Print(Region.Desert, broad));
        Assert.Equal(Print(Region.Southeast, saguaro), Print(Region.Boreal, saguaro));
    }

    [Fact]
    public void A_short_desert_tree_is_a_conifer_only_if_its_survey_says_so()
    {
        int tall = 0;
        for (int i = 0; i < 500; i++)
        {
            var t = new CourseTree(new P2(i * 2.3, -i * 1.9), 6, 3, TreeKind.Single);
            Assert.NotEqual(TreeForm.Conifer, TreeShape.FormOf(t, Region.Desert));
            Assert.Equal(TreeForm.Conifer, TreeShape.FormOf(t with { Crown = 3.5, Conifer = true }, Region.Desert));
            if (TreeShape.FormOf(t with { Height = 16, Crown = 6 }, Region.Desert) == TreeForm.Conifer) tall++;
        }
        Assert.True(tall > 20, $"{tall} of 500 tall trees were conifers");
    }

    [Theory]
    [InlineData(15, 7)]     // a broad live oak
    [InlineData(30, 4)]     // a tall pine
    [InlineData(10, 4.5)]   // a crown nearly half as wide as the tree is tall
    [InlineData(3, 1)]      // a shrub
    public void A_tree_too_big_or_broad_for_a_palm_is_never_one(double height, double crown)
    {
        for (int i = 0; i < 500; i++)
        {
            var t = new CourseTree(new P2(i * 2.3, -i * 1.9), height, crown, TreeKind.Single);
            Assert.NotEqual(TreeForm.Palm, TreeShape.FormOf(t, Region.Tropical));
        }
    }

    [Fact]
    public void Trees_cleared_round_a_tee_are_not_in_play()
    {
        var hole = new Hole(1, "Open", 4, Tee: new P2(0, 0), Pin: new P2(300, 0), TeeAim: new P2(200, 0),
            Fairways: Array.Empty<Shape>(), Greens: new[] { new Ellipse(new P2(300, 0), 15, 15) },
            Bunkers: Array.Empty<Shape>(), Water: Array.Empty<Shape>(), Bounds: new Bounds(new P2(-100, -100), new P2(400, 100)));
        var nearTee = new CourseTree(new P2(10, 5), 15, 4, TreeKind.Single);
        var downTheHole = new CourseTree(new P2(150, 20), 15, 4, TreeKind.Single);
        var course = new Course("Test", new[] { hole }) { SharedLayout = true, Trees = new[] { nearTee, downTheHole } };
        Assert.Equal(new[] { downTheHole }, course.StandingTrees);
        // A low shot straight through where the hidden tree was isn't stopped by it.
        var path = Enumerable.Range(0, 21).Select(i => new FlightPoint(i * 0.05, i * 1.0, 3, 5)).ToArray();
        Assert.Null(course.Obstacles!.FirstContact(path, new P2(0, 0), new Random(1)));
    }
}
