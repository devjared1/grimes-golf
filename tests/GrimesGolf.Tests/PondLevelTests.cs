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
    /// <summary>The reservoir with the creek's channel 0.8 wu deep along z = 0 from x 15 on: on down the dam, and on under the lake as the elevation data has it.</summary>
    private static double Channelled(P2 p) => Reservoir(p) - (p.X > 15 && Math.Abs(p.Z) < 3 ? 0.8 : 0);

    [Fact]
    public void A_creek_running_out_of_a_raised_pond_leaves_it_at_the_ponds_level_and_falls_away_down_its_course()
    {
        // The reservoir's outline overshoots the dam (the water at its flat, 5, and the bank raised round it), and a
        // creek mapped as a line runs out of it over the dam and down the face. It used to keep its course right up
        // to the outline, 1.5 wu and more under the water beside it: a step, with the carved bed showing.
        var terrain = new Terrain(Area, 1.0, Channelled);
        var pond = Box(-30, -13, 24, 13);
        var creek = new Strip(new[] { new P2(10, 0), new P2(70, 0) }, 6);
        terrain.Sculpt(Array.Empty<Shape>(), Array.Empty<Shape>(), new Shape[] { pond, creek });
        double level = terrain.WaterLevel(pond)!.Value;
        Assert.Equal(5, level, 2);
        Assert.Null(terrain.WaterLevel(creek));

        // Where it leaves the pond it's at the pond's level: no step down, and no higher than the water.
        foreach (double z in new[] { -2.0, 0, 2 })
        {
            Assert.InRange(terrain.HeightAt(new P2(24.5, z)), level - 0.05, level + 1e-6);
            Assert.InRange(terrain.HeightAt(new P2(25.5, z)), level - 0.15, level + 1e-6);
            // Just inside, the bed shelves down from the water's edge as round the rest of the pond: the channel
            // under the lake (0.9 wu below the edge here) is filled at the mouth.
            Assert.InRange(terrain.HeightAt(new P2(23.5, z)), level - 0.2, level - 0.1 + 1e-6);
        }
        // From there it falls away smoothly down its own course, never rising, its banks above it ...
        double before = double.MaxValue;
        for (double x = 24; x <= 50; x += 0.5)
        {
            double h = terrain.HeightAt(new P2(x, 0));
            Assert.True(h <= before + 1e-6, $"the creek rises at x {x}");
            before = h;
            if (x > 26) Assert.True(terrain.HeightAt(new P2(x, 5)) >= h - 1e-6, $"the creek's bank at x {x} is above it");
        }
        // ... gentler than the dam's face it runs down (1 in 1), the first wu of it nearly level, and as it was beyond its run.
        for (double x = 25; x < 40; x += 1)
            Assert.True(terrain.HeightAt(new P2(x, 0)) - terrain.HeightAt(new P2(x + 1, 0)) < 0.9, $"a drop at x {x}");
        Assert.True(level - terrain.HeightAt(new P2(26, 0)) < 0.15);
        double run = Terrain.OutflowRun(level + 0.1 - Channelled(new P2(24, 0)));
        Assert.Equal(Channelled(new P2(26 + run, 0)), terrain.HeightAt(new P2(26 + run, 0)), 6);
        // The bank beside the creek is raised as round the rest of the pond, and the bed well inside is as carved.
        Assert.True(terrain.HeightAt(new P2(24.5, 10)) >= level);
        Assert.True(terrain.HeightAt(new P2(10, 0)) < level - 1);
    }

    [Fact]
    public void A_tee_against_a_pond_is_never_below_its_water()
    {
        // A tee on the dam's face, right against the reservoir: the mean of the ground under it is well below the
        // water (5), which stood above the tee beside it. It's built up to just above the water; its neighbor, which
        // touches it, shares its level; a tee away from the pond is leveled as before.
        var terrain = new Terrain(Area, 1.0, Reservoir);
        var pond = Box(-30, -13, 24, 13);
        terrain.Sculpt(Array.Empty<Shape>(), Array.Empty<Shape>(), new Shape[] { pond });
        double level = terrain.WaterLevel(pond)!.Value;
        var tee = Box(26, -5, 34, 5);
        var next = Box(34.5, -5, 42, 5);
        var away = Box(-60, 30, -50, 40);
        Assert.True(terrain.HeightAt(new P2(30, 0)) < level - 1);
        Assert.Single(terrain.PadsBelowWater(new Shape[] { tee, next, away }));

        terrain.LevelTees(new Shape[] { tee, next, away }, new Shape[] { pond });
        double top = terrain.HeightAt(new P2(30, 0));
        Assert.True(top >= level + TeeGround.PondFreeboard - 1e-6, $"the tee at {top:0.00}, the water at {level:0.00}");
        Assert.Equal(top, terrain.HeightAt(new P2(27, -4)), 5);
        Assert.Equal(top, terrain.HeightAt(new P2(38, 0)), 5);
        Assert.Equal(6, terrain.HeightAt(new P2(-55, 35)), 6);
        Assert.Empty(terrain.PadsBelowWater(new Shape[] { tee, next, away }));
    }
}
