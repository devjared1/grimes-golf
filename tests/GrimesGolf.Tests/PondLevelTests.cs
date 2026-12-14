using GrimesGolf.Core.Course;
using Xunit;

namespace GrimesGolf.Tests;

/// <summary>A pond's level: the elevation data's flat where it has a clear one, else just below the lowest bank (Terrain).</summary>
public sealed class PondLevelTests
{
    private static readonly Bounds Area = new(new P2(-80, -60), new P2(80, 60));

    private static Polygon Box(double x0, double z0, double x1, double z1) =>
        new(new[] { new P2(x0, z0), new P2(x1, z0), new P2(x1, z1), new P2(x0, z1) });

    /// <summary>
    /// A reservoir behind a dam, as a hydro-flattened model has it: the water flat at 5 over x -40..20, the land round
    /// it at 6, the dam's crest at 6 from x 20 to 22, and its downstream face falling 1 in 1 to the valley floor at 0.
    /// </summary>
    private static double Reservoir(P2 p)
    {
        if (p.X >= -40 && p.X < 20 && Math.Abs(p.Z) < 15) return 5;
        if (p.X <= 22) return 6;
        return Math.Max(0, 6 - (p.X - 22));
    }

    /// <summary>The lowest of the ground along an outline, sampled every world unit as the terrain does.</summary>
    private static double LowestBank(Terrain t, Polygon outline)
    {
        double low = double.MaxValue;
        var pts = outline.Points;
        for (int i = 0; i < pts.Count; i++)
        {
            P2 a = pts[i], b = pts[(i + 1) % pts.Count];
            int steps = Math.Max(1, (int)(a.DistanceTo(b) / 1.0));
            for (int s = 0; s < steps; s++) low = Math.Min(low, t.HeightAt(a + (b - a) * ((double)s / steps)));
        }
        return low;
    }

    [Fact]
    public void A_hydro_flat_pond_sits_at_its_flat_though_its_outline_strays_down_the_dam()
    {
        // The outline is drawn inside the water on three sides, but on the fourth it overshoots the dam and ends 2 wu
        // down its face (at height 4): the lowest bank would put the water 1.1 wu below its real level.
        var terrain = new Terrain(Area, 1.0, Reservoir);
        var pond = Box(-30, -13, 24, 13);
        double bank = LowestBank(terrain, pond);
        Assert.Equal(4, bank, 1);
        terrain.Sculpt(Array.Empty<Shape>(), Array.Empty<Shape>(), new Shape[] { pond });

        var level = terrain.WaterLevel(pond);
        Assert.NotNull(level);
        Assert.Equal(5, level!.Value, 2);   // the flat, not the lowest bank (3.9)
        // The bed is under the water everywhere, the stretch over the dam's face included.
        foreach (var p in new[] { new P2(-25, 0), new P2(0, 10), new P2(19, 0), new P2(23.5, 5) })
            Assert.True(terrain.HeightAt(p) < level, $"bed at {p.X},{p.Z} is under the water");
        // The dam's face beside the outline is raised to just above the water, so the water doesn't show standing
        // above it and the dry ground there isn't under the water's level ...
        for (double z = -12; z <= 12; z += 3)
            Assert.True(terrain.HeightAt(new P2(24.5, z)) >= level, $"bank beside the outline at z {z} is above the water");
        // ... eased back down the face, which is left as it was beyond.
        Assert.True(terrain.HeightAt(new P2(26, 0)) < terrain.HeightAt(new P2(24.5, 0)));
        Assert.Equal(Reservoir(new P2(40, 0)), terrain.HeightAt(new P2(40, 0)), 6);
        Assert.Equal(Reservoir(new P2(-60, 40)), terrain.HeightAt(new P2(-60, 40)), 6);
    }

    [Fact]
    public void A_flat_that_agrees_with_the_bank_keeps_the_banks_level()
    {
        // Drawn inside the water all round: the bank is the flat, and the level is just below it as it always was.
        var terrain = new Terrain(Area, 1.0, Reservoir);
        var pond = Box(-30, -13, 15, 13);
        double bank = LowestBank(terrain, pond);
        terrain.Sculpt(Array.Empty<Shape>(), Array.Empty<Shape>(), new Shape[] { pond });
        Assert.Equal(bank - 0.1, terrain.WaterLevel(pond)!.Value, 6);
        Assert.Equal(6, terrain.HeightAt(new P2(0, 20)), 6);   // nothing raised round it
    }

    [Fact]
    public void Water_lying_well_below_its_banks_sits_at_its_flat()
    {
        // A pond in a cut: the water flat at 2, the banks at 4 right to the outline.
        var terrain = new Terrain(Area, 1.0, p => Math.Abs(p.X) < 20 && Math.Abs(p.Z) < 15 ? 2 : 4);
        var pond = Box(-20, -15, 20, 15);
        terrain.Sculpt(Array.Empty<Shape>(), Array.Empty<Shape>(), new Shape[] { pond });
        Assert.Equal(2, terrain.WaterLevel(pond)!.Value, 2);
        Assert.Equal(4, terrain.HeightAt(new P2(0, 25)), 6);
    }

    [Fact]
    public void A_pond_without_a_flat_keeps_the_lowest_banks_level()
    {
        // Dug since the survey (or coarse data): the ground under it is the slope round it, with no flat in it.
        Func<P2, double> slope = p => p.X * 0.04 + p.Z * 0.01 + 0.002 * (p.X * p.X + p.Z * p.Z);
        var terrain = new Terrain(Area, 1.0, slope);
        var pond = Box(-15, -12, 15, 12);
        double bank = LowestBank(terrain, pond);
        terrain.Sculpt(Array.Empty<Shape>(), Array.Empty<Shape>(), new Shape[] { pond });
        Assert.Equal(bank - 0.1, terrain.WaterLevel(pond)!.Value, 6);
        foreach (var p in new[] { new P2(-16, 0), new P2(0, 13), new P2(20, 20) })
            Assert.Equal(slope(p), terrain.HeightAt(p), 6);   // the ground round it as it was
    }

    [Fact]
    public void A_pond_too_small_for_a_flat_keeps_the_lowest_banks_level()
    {
        // A pond a few grid cells across, on a flat that's above one of its banks: too little inside it to trust a
        // flat, so the bank decides, as it did.
        var terrain = new Terrain(Area, 2.0, p => p.X < 3 ? 5 : 3);
        var pond = Box(-4, -3, 4, 3);
        double bank = LowestBank(terrain, pond);
        terrain.Sculpt(Array.Empty<Shape>(), Array.Empty<Shape>(), new Shape[] { pond });
        Assert.Equal(bank - 0.1, terrain.WaterLevel(pond)!.Value, 6);
        Assert.Equal(3, terrain.HeightAt(new P2(6, 0)), 6);   // no bank raised
    }
}
