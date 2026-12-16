using GrimesGolf.Core;
using GrimesGolf.Core.Course;
using Xunit;

namespace GrimesGolf.Tests;

/// <summary>Wet ground under a surveyed tree (<see cref="TreeSites"/>): it picks the species drawn, and nothing about play.</summary>
public sealed class TreeSitesTests
{
    /// <summary>A 1 x 1 km frame at 40° N; one degree of latitude is 111 km.</summary>
    private static readonly GeoFrame Frame = new(40, -105, 111_000, 85_000);

    /// <summary>Land cover over the frame's first 1000 x 1000 wu: woody wetland where z &lt; 300, deciduous forest beyond.</summary>
    private static LandCoverGrid Cover()
    {
        var codes = new byte[10 * 10];
        for (int y = 0; y < 10; y++)
            for (int x = 0; x < 10; x++)
                codes[y * 10 + x] = (byte)(x < 3 ? 90 : 41);
        using var ms = new MemoryStream();
        LandCoverGrid.Save(ms, 10, 10, -105, 40, -105 + 1000 / 85_000.0, 40 + 1000 / 111_000.0, codes);
        ms.Position = 0;
        return LandCoverGrid.Load(ms);
    }

    private static CourseTree Tree(double x, double z) => new(new P2(x, z), 15, 4, TreeKind.Single);

    [Fact]
    public void ATreeByMappedWaterOrInWetlandIsOnWetGround()
    {
        var pond = new Polygon([new P2(500, 500), new P2(540, 500), new P2(540, 540), new P2(500, 540)]);
        var trees = TreeSites.Mark([Tree(500, 100), Tree(500, 700), Tree(550, 520), Tree(500, 5000)], Cover(), Frame, [pond]);
        Assert.True(trees[0].Wet);      // in the wetland
        Assert.False(trees[1].Wet);     // in the woods
        Assert.True(trees[2].Wet);      // beside the pond
        Assert.False(trees[3].Wet);     // off the map, and away from water
        Assert.True(TreeSites.IsWetland(95));
        Assert.False(TreeSites.IsWetland(42));
    }

    [Fact]
    public void WithoutLandCoverOrWaterNothingChanges()
    {
        var trees = Enumerable.Range(0, 50).Select(i => Tree(i * 20, i * 7)).ToList();
        Assert.Same(trees, TreeSites.Mark(trees, null, Frame, []));
        Assert.Same(trees, TreeSites.Mark(trees, Cover(), null, []));
        Assert.Equal(trees, TreeSites.Mark(trees, null, null, [new Ellipse(new P2(-5000, 0), 10, 10)]));
    }

    [Fact]
    public void WetGroundChangesNothingAboutPlay()
    {
        var hole = new Hole(1, "Open", 4, Tee: new P2(0, 0), Pin: new P2(300, 0), TeeAim: new P2(200, 0),
            Fairways: Array.Empty<Shape>(), Greens: new[] { new Ellipse(new P2(300, 0), 15, 15) },
            Bunkers: Array.Empty<Shape>(), Water: Array.Empty<Shape>(), Bounds: new Bounds(new P2(-100, -100), new P2(400, 100)));
        var trees = Enumerable.Range(0, 200).Select(i => new CourseTree(new P2(i * 4.1, i * 2.3), 10 + i % 15, 2 + i % 5, TreeKind.Dense)).ToList();
        var wet = trees.Select(t => t with { Wet = true }).ToList();
        Assert.Equal(CourseFingerprint.Of([hole], null, trees), CourseFingerprint.Of([hole], null, wet));
        Assert.Equal(trees.Select(TreeShape.IsConifer), wet.Select(TreeShape.IsConifer));
    }
}
