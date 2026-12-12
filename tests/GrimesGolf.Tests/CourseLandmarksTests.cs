using GrimesGolf.Core;
using GrimesGolf.Core.Course;
using Xunit;

namespace GrimesGolf.Tests;

public class CourseLandmarksTests
{
    // One world unit per 0.00001 degree each way, from 33 N 82 W.
    private static readonly GeoFrame Frame = new(33, -82, 100000, 100000);

    [Fact]
    public void Bridges_and_beds_are_read_in_the_course_s_own_frame()
    {
        var marks = CourseLandmarks.Parse("""
            { "stoneBridges": [[33.0001, -81.9998]],
              "azaleas": [[[33.0, -82.0], [33.0003, -82.0], [33.0003, -81.9997], [33.0, -81.9997]]] }
            """, Frame);
        var bridge = Assert.Single(marks.StoneBridges);
        Assert.Equal(10, bridge.X, 6);
        Assert.Equal(20, bridge.Z, 6);
        var bed = Assert.Single(marks.AzaleaBeds);
        Assert.True(bed.Contains(new P2(15, 15)));
        Assert.False(bed.Contains(new P2(35, 15)));
    }

    [Fact]
    public void Only_a_bridge_at_a_marked_spot_is_a_stone_bridge()
    {
        var marks = new CourseLandmarks(new[] { new P2(10, 20) }, Array.Empty<Polygon>());
        Assert.True(marks.IsStoneBridge(new Strip(new[] { new P2(0, 20), new P2(20, 20) }, 2.5)));
        Assert.True(marks.IsStoneBridge(new Strip(new[] { new P2(0, 24), new P2(20, 24) }, 2.5)));
        Assert.False(marks.IsStoneBridge(new Strip(new[] { new P2(0, 60), new P2(20, 60) }, 2.5)));
        Assert.False(CourseLandmarks.None.IsStoneBridge(new Strip(new[] { new P2(0, 20), new P2(20, 20) }, 2.5)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[1, 2]")]
    [InlineData("""{ "stoneBridges": "over there", "azaleas": 3 }""")]
    [InlineData("""{ "stoneBridges": [[33.0], [91, 0], ["a", "b"]], "azaleas": [[[33.0, -82.0], [33.1, -82.0]], 7] }""")]
    public void What_cant_be_read_is_left_out(string? json) => Assert.Same(CourseLandmarks.None, CourseLandmarks.Parse(json, Frame));

    [Fact]
    public void A_course_s_manifest_carries_its_landmarks()
    {
        string folder = Path.Combine(Path.GetTempPath(), "gg-landmarks-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            File.WriteAllText(Path.Combine(folder, CoursePack.MapFile), "<osm/>");
            File.WriteAllText(Path.Combine(folder, CoursePack.ManifestFile),
                """{ "id": "somewhere", "name": "Somewhere", "version": 3, "landmarks": { "stoneBridges": [[33.0001, -81.9998]] } }""");
            var pack = CoursePack.Read(folder);
            Assert.Single(CourseLandmarks.Parse(pack.Landmarks, Frame).StoneBridges);

            File.WriteAllText(Path.Combine(folder, CoursePack.ManifestFile), """{ "id": "somewhere", "name": "Somewhere", "version": 3 }""");
            Assert.Equal("", CoursePack.Read(folder).Landmarks);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    /// <summary>The landmarks kept in the project (tools/landmarks) are ones the game can read.</summary>
    [Fact]
    public void The_landmarks_in_the_project_can_be_read()
    {
        string? dir = AppContext.BaseDirectory;
        while (dir != null && !Directory.Exists(Path.Combine(dir, "tools", "landmarks"))) dir = Path.GetDirectoryName(dir);
        Assert.NotNull(dir);
        var files = Directory.GetFiles(Path.Combine(dir!, "tools", "landmarks"), "*.json");
        Assert.NotEmpty(files);
        foreach (var file in files)
        {
            Assert.True(CoursePack.ValidId(Path.GetFileNameWithoutExtension(file)), file);
            var marks = CourseLandmarks.Parse(File.ReadAllText(file), Frame);
            Assert.False(marks.IsEmpty, file);
        }
    }

    // ---- trees, areas, clear rings and props -------------------------------------------------------

    /// <summary>A square ring from (x0, z0) to (x1, z1) wu, in latitude and longitude for <see cref="Frame"/>.</summary>
    private static string Square(double x0, double z0, double x1, double z1)
    {
        string P(double x, double z) => $"[{33 + x / 100000:0.#######}, {-82 + z / 100000:0.#######}]";
        return $"[{P(x0, z0)}, {P(x1, z0)}, {P(x1, z1)}, {P(x0, z1)}]";
    }

    private const string Everything = """
        { "trees": [{ "species": "Monterey-Cypress", "at": [33.0001, -81.9998], "height": 9, "lean": 15, "facing": 370 },
                    { "species": "sabal-palmetto", "at": [33.0002, -82.0] },
                    { "at": [33.0002, -82.0] }, { "species": "white-oak" }],
          "areas": [{ "kind": "flowers", "flower": "dogwood", "ring": RING1, "count": 12 },
                    { "kind": "azaleas", "ring": RING1 },
                    { "kind": "flowers", "color": "#ffcc00", "ring": RING1 },
                    { "kind": "stand", "species": "sabal-palmetto", "height": 12, "ring": RING2 },
                    { "kind": "stand", "ring": RING2 },
                    { "kind": "native-grass", "ring": RING2 },
                    { "kind": "volcano", "ring": RING2 },
                    { "kind": "flowers", "ring": [[33.0, -82.0]] }],
          "clear": [RING3, [[33.0, -82.0]]],
          "props": [{ "kind": "grandstand", "at": [33.0003, -82.0], "facing": -40, "seats": 400, "crowd": true },
                    { "kind": "tent", "at": [33.0004, -82.0] }, { "at": [33.0, -82.0] }] }
        """;

    private static string EverythingJson => Everything.Replace("RING1", Square(0, 0, 30, 30)).Replace("RING2", Square(100, 0, 140, 40)).Replace("RING3", Square(200, 0, 220, 20));

    [Fact]
    public void Trees_areas_clear_rings_and_props_are_read()
    {
        var marks = CourseLandmarks.Parse(EverythingJson, Frame);

        Assert.Equal(2, marks.Trees.Count);
        var cypress = marks.Trees[0];
        Assert.Equal("monterey-cypress", cypress.Species);
        Assert.Equal(10, cypress.At.X, 6);
        Assert.Equal(20, cypress.At.Z, 6);
        Assert.Equal(9, cypress.Height);
        Assert.Equal(15, cypress.Lean);
        Assert.Equal(10, cypress.Facing, 6);
        Assert.True(cypress.ToTree().Conifer);
        // A palm without a height gets its species' own, and plays as a broadleaf.
        Assert.Equal(LandmarkSpecies.Height("sabal-palmetto"), marks.Trees[1].Height);
        Assert.False(marks.Trees[1].ToTree().Conifer);

        Assert.Equal(5, marks.Areas.Count);
        Assert.Equal((LandmarkAreaKind.Flowers, "dogwood", (int?)12), (marks.Areas[0].Kind, marks.Areas[0].Flower, marks.Areas[0].Count));
        Assert.Equal("azalea", marks.Areas[1].Flower);
        Assert.Equal(("bed", "#ffcc00"), (marks.Areas[2].Flower, marks.Areas[2].Color));
        Assert.Equal((LandmarkAreaKind.Stand, "sabal-palmetto", (double?)12), (marks.Areas[3].Kind, marks.Areas[3].Species, marks.Areas[3].Height));
        Assert.Equal(LandmarkAreaKind.NativeGrass, marks.Areas[4].Kind);
        Assert.True(marks.Areas[3].Ring.Contains(new P2(120, 20)));

        Assert.True(Assert.Single(marks.Clear).Contains(new P2(210, 10)));

        Assert.Equal(2, marks.Props.Count);
        Assert.Equal(new LandmarkProp("grandstand", marks.Props[0].At, 320, 400, true), marks.Props[0]);
        Assert.Equal(30, marks.Props[0].At.X, 6);
        Assert.Equal(new LandmarkProp("tent", marks.Props[1].At), marks.Props[1]);
        Assert.False(marks.IsEmpty);
        Assert.True(marks.ChangesTrees);
    }

    [Fact]
    public void Written_out_they_read_back_the_same_and_other_entries_are_kept()
    {
        var marks = CourseLandmarks.Parse(EverythingJson, Frame);
        string json = marks.ToJson(Frame, """{ "note": "kept", "props": [] }""");
        Assert.Contains("\"note\": \"kept\"", json);
        var again = CourseLandmarks.Parse(json, Frame);
        Assert.Equal(marks.Trees, again.Trees);
        Assert.Equal(marks.Props.Select(p => (p.Kind, Math.Round(p.At.X, 1), Math.Round(p.At.Z, 1), p.Facing, p.Seats, p.Crowd)),
                     again.Props.Select(p => (p.Kind, Math.Round(p.At.X, 1), Math.Round(p.At.Z, 1), p.Facing, p.Seats, p.Crowd)));
        Assert.Equal(marks.Areas.Select(a => (a.Kind, a.Flower, a.Species, a.Color, a.Count, a.Height, a.Ring.Points.Count)),
                     again.Areas.Select(a => (a.Kind, a.Flower, a.Species, a.Color, a.Count, a.Height, a.Ring.Points.Count)));
        Assert.Equal(marks.Clear.Count, again.Clear.Count);
        // Nothing left: every list goes, the rest stays.
        Assert.Equal("""{ "note": "kept" }""".Replace(" ", ""), CourseLandmarks.None.ToJson(Frame, json).Replace(" ", "").Replace("\n", "").Replace("\r", ""));
    }

    [Fact]
    public void Georgia_pines_reads_as_it_did()
    {
        // Its bridges and azaleas come through as they always have, whatever else the file holds.
        string? dir = AppContext.BaseDirectory;
        while (dir != null && !Directory.Exists(Path.Combine(dir, "tools", "landmarks"))) dir = Path.GetDirectoryName(dir);
        var frame = new GeoFrame(33.49, -82.02, 110900, 92800);
        var marks = CourseLandmarks.Parse(File.ReadAllText(Path.Combine(dir!, "tools", "landmarks", "georgia-pines.json")), frame);
        Assert.Equal(3, marks.StoneBridges.Count);
        Assert.Equal(new[] { 12, 7 }, marks.AzaleaBeds.Select(b => b.Points.Count));
    }

    private static CourseTree Surveyed(double x, double z) => new(new P2(x, z), 15, 4, TreeKind.Single);

    [Fact]
    public void A_named_tree_takes_the_place_of_the_surveyed_trees_in_its_crown()
    {
        var marks = CourseLandmarks.None with { Trees = [new LandmarkTree("monterey-cypress", new P2(50, 50), 10, Crown: 5)] };
        var standing = marks.Plant([Surveyed(52, 50), Surveyed(50, 54.9), Surveyed(60, 50)], null);
        Assert.Equal(new[] { new P2(60, 50), new P2(50, 50) }, standing.Select(t => t.At));
        var cypress = standing[1];
        Assert.Equal(("monterey-cypress", (bool?)true, 10.0, 5.0), (cypress.Species, cypress.Conifer, cypress.Height, cypress.Crown));
    }

    [Fact]
    public void A_clear_ring_takes_out_the_surveyed_trees_in_it()
    {
        var ring = new Polygon([new P2(0, 0), new P2(20, 0), new P2(20, 20), new P2(0, 20)]);
        var marks = CourseLandmarks.None with { Clear = [ring] };
        Assert.Equal(new[] { new P2(30, 10) }, marks.Plant([Surveyed(10, 10), Surveyed(30, 10)], null).Select(t => t.At));
    }

    [Fact]
    public void A_stand_makes_the_surveyed_trees_in_it_its_species_or_with_a_count_replaces_them()
    {
        var ring = new Polygon([new P2(0, 0), new P2(40, 0), new P2(40, 40), new P2(0, 40)]);
        var survey = new[] { Surveyed(10, 10), Surveyed(30, 30), Surveyed(80, 80) };

        var recolored = (CourseLandmarks.None with { Areas = [new LandmarkArea(LandmarkAreaKind.Stand, ring) { Species = "sabal-palmetto" }] }).Plant(survey, null);
        Assert.Equal(3, recolored.Count);
        Assert.Equal(new string?[] { "sabal-palmetto", "sabal-palmetto", null }, recolored.Select(t => t.Species));
        Assert.Equal(15, recolored[0].Height);   // where it stood, as tall as it was

        var marks = CourseLandmarks.None with { Areas = [new LandmarkArea(LandmarkAreaKind.Stand, ring) { Species = "sabal-palmetto", Count = 10, Height = 12 }] };
        var planted = marks.Plant(survey, null);
        Assert.Equal(11, planted.Count);
        Assert.Contains(planted, t => t.At == new P2(80, 80) && t.Species == null);
        var palms = planted.Where(t => t.Species == "sabal-palmetto").ToList();
        Assert.Equal(10, palms.Count);
        Assert.All(palms, t => Assert.True(ring.Contains(t.At) && t.Height is > 9 and < 14.5 && t.Conifer == false));
        // The same every time.
        Assert.Equal(planted, marks.Plant(survey, null));
    }

    [Fact]
    public void A_stand_plants_nothing_on_the_fairway()
    {
        var fairway = new Strip([new P2(0, 20), new P2(200, 20)], 20);
        var hole = new Hole(1, "Test", 4, new P2(0, 0), new P2(190, 20), new P2(120, 20), [fairway], [new Ellipse(new P2(195, 20), 8, 8)],
            [], [], new Bounds(new P2(-50, -50), new P2(250, 100)));
        var ring = new Polygon([new P2(50, 0), new P2(100, 0), new P2(100, 50), new P2(50, 50)]);
        var marks = CourseLandmarks.None with { Areas = [new LandmarkArea(LandmarkAreaKind.Stand, ring) { Species = "loblolly-pine", Count = 30 }] };
        var planted = marks.Plant(null, hole);
        Assert.NotEmpty(planted);
        Assert.All(planted, t => Assert.False(fairway.Contains(t.At)));
        Assert.All(planted, t => Assert.True(t.Conifer));
    }

    [Fact]
    public void Named_trees_stand_on_the_course_and_a_ball_hits_them()
    {
        var hole = new Hole(1, "Test", 4, new P2(0, 0), new P2(300, 0), new P2(200, 0), [], [], [], [], new Bounds(new P2(-50, -50), new P2(350, 50)));
        var marks = CourseLandmarks.None with
        {
            Trees = [new LandmarkTree("loblolly-pine", new P2(100, 0), 20)],
            Clear = [new Polygon([new P2(140, -10), new P2(160, -10), new P2(160, 10), new P2(140, 10)])],
        };
        var trunk = Enumerable.Range(0, 300).Select(i => new FlightPoint(i * 0.01, i * 1.0, 1, 0)).ToArray();

        // Surveyed: the named tree stands with them, the one in the clear ring is gone.
        var surveyed = new Course("Test", [hole]) { SharedLayout = true, Trees = [Surveyed(150, 0), Surveyed(100, 30)], Landmarks = marks };
        Assert.Equal(new[] { new P2(100, 30), new P2(100, 0) }, surveyed.StandingTrees!.Select(t => t.At));
        Assert.Equal(new P2(100, 0), Assert.Single(surveyed.NamedTrees).At);
        Assert.Equal(new P2(100, 0), surveyed.Obstacles!.FirstContact(trunk, new P2(0, 0), new Random(1))!.Value.TreeAt);

        // Not surveyed: the named tree is the one tree in play.
        var planted = new Course("Test", [hole]) { SharedLayout = true, Landmarks = marks };
        Assert.Null(planted.StandingTrees);
        Assert.Equal(new P2(100, 0), planted.Obstacles!.FirstContact(trunk, new P2(0, 0), new Random(1))!.Value.TreeAt);
        Assert.Null(new Course("Test", [hole]) { SharedLayout = true }.Obstacles);
    }

    [Fact]
    public void Only_landmarks_that_change_the_trees_change_the_fingerprint()
    {
        var hole = new Hole(1, "Test", 4, new P2(0, 0), new P2(300, 0), new P2(200, 0), [], [], [], [], new Bounds(new P2(-50, -50), new P2(350, 50)));
        var plain = new Course("Test", [hole]) { SharedLayout = true, Trees = [Surveyed(150, 0)] };
        string before = CourseFingerprint.Of(plain);
        Assert.Equal(before, CourseFingerprint.Of(plain with { Landmarks = new CourseLandmarks([new P2(1, 1)], []) { Props = [new LandmarkProp("tent", new P2(5, 5))] } }));
        Assert.NotEqual(before, CourseFingerprint.Of(plain with { Landmarks = CourseLandmarks.None with { Trees = [new LandmarkTree("redcedar", new P2(100, 0), 8)] } }));
    }
}
