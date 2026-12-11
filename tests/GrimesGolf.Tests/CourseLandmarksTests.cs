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
            Assert.True(marks.StoneBridges.Count + marks.AzaleaBeds.Count > 0, file);
        }
    }
}
