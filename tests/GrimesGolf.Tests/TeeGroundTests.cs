using GrimesGolf.Core.Course;
using Xunit;

namespace GrimesGolf.Tests;

/// <summary>Tees built level, and the room kept round them (TeeGround).</summary>
public sealed class TeeGroundTests
{
    private static readonly Bounds Area = new(new P2(-100, -100), new P2(100, 100));

    private static Polygon Box(double x0, double z0, double x1, double z1) =>
        new(new[] { new P2(x0, z0), new P2(x1, z0), new P2(x1, z1), new P2(x0, z1) });

    /// <summary>The steepest slope over a shape (sampled every half wu inside it).</summary>
    private static double SteepestOn(Terrain t, Shape s)
    {
        double most = 0;
        var b = s.Box;
        for (double x = b.Min.X; x <= b.Max.X; x += 0.5)
            for (double z = b.Min.Z; z <= b.Max.Z; z += 0.5)
                if (s.Contains(new P2(x, z))) most = Math.Max(most, t.Gradient(new P2(x, z), 0.25).Length);
        return most;
    }

    [Fact]
    public void A_tee_on_a_side_slope_is_made_flat()
    {
        // A 25% side slope across the hole, with a little roll along it.
        var terrain = new Terrain(Area, 2.0, p => p.Z * 0.25 + Math.Sin(p.X / 7) * 0.4);
        var tee = Box(-6, -4, 6, 4);
        Assert.True(SteepestOn(terrain, tee) > 0.2);
        terrain.LevelTees(new[] { tee });

        Assert.True(SteepestOn(terrain, tee) < 0.001, "flat to a tenth of a percent");
        // Level at about the mean of the ground that was there (0 on the middle of the slope).
        Assert.InRange(terrain.HeightAt(new P2(0, 0)), -0.4, 0.4);
        // Ground well away is as it was.
        Assert.Equal(60 * 0.25 + Math.Sin(0) * 0.4, terrain.HeightAt(new P2(0, 60)), 3);
    }

    [Fact]
    public void The_leveled_tee_eases_into_the_ground_without_a_cliff()
    {
        var terrain = new Terrain(Area, 2.0, p => p.Z * 0.25);
        var tee = Box(-6, -4, 6, 4);
        terrain.LevelTees(new[] { tee });
        // Walking out from the tee across the slope, the bank up from it is never a cliff (under 35 degrees on a 14-degree hill).
        double last = terrain.HeightAt(new P2(0, 4));
        for (double z = 4.5; z <= 40; z += 0.5)
        {
            double h = terrain.HeightAt(new P2(0, z));
            Assert.True(Math.Abs(h - last) / 0.5 < 0.7, $"too steep at z = {z}: {(h - last) / 0.5:0.00}");
            last = h;
        }
        Assert.Equal(40 * 0.25, terrain.HeightAt(new P2(0, 40)), 3);
    }

    [Fact]
    public void Tees_side_by_side_get_a_mowable_bank_between_them()
    {
        var terrain = new Terrain(Area, 2.0, p => p.X * 0.3);   // a steep fall along the hole
        var back = Box(-36, -4, -24, 4);
        var front = Box(-12, -4, 0, 4);   // 12 wu in front of it
        terrain.LevelTees(new[] { back, front });
        Assert.True(SteepestOn(terrain, back) < 0.001);
        Assert.True(SteepestOn(terrain, front) < 0.001);
        double drop = Math.Abs(terrain.HeightAt(new P2(-30, 0)) - terrain.HeightAt(new P2(-6, 0)));
        Assert.True(drop > 0.5, "each keeps a level of its own");
        Assert.True(drop <= TeeGround.MaxBank * (12 - 2 * TeeGround.FlatMargin) + 0.01, $"the two levels are {drop:0.00} apart");

        // Tees that touch share one level.
        var touching = new Terrain(Area, 2.0, p => p.X * 0.3);
        touching.LevelTees(new[] { Box(-24, -4, -12, 4), Box(-12, -4, 0, 4) });
        Assert.Equal(touching.HeightAt(new P2(-18, 0)), touching.HeightAt(new P2(-6, 0)), 3);
    }

    [Theory]
    [InlineData(0.45)]
    [InlineData(0.55)]
    public void The_bank_of_a_tee_cut_into_a_steep_hill_is_spread_until_it_is_gentle(double hill)
    {
        // A pad 19 wu across the hill with its flat margin: the ground moved at its edges is several wu.
        var terrain = new Terrain(Area, 2.0, p => p.Z * hill);
        var tee = new Ellipse(new P2(0, 0), TeeGround.PadRadius, TeeGround.PadRadius);
        terrain.LevelTees(new Shape[] { tee });
        Assert.True(SteepestOn(terrain, tee) < 0.001);
        for (double x = -40; x <= 40; x++)
            for (double z = -40; z <= 40; z++)
                Assert.True(terrain.Gradient(new P2(x, z)).Length < 0.8, $"{terrain.Gradient(new P2(x, z)).Length:0.00} at {x},{z}");
        double past = TeeGround.PadRadius + TeeGround.FlatMargin + TeeGround.EaseReach + 4;
        Assert.Equal(past * hill, terrain.HeightAt(new P2(0, past)), 3);
    }

    [Fact]
    public void A_cliff_that_was_there_by_a_tee_stays_one()
    {
        double Cliff(P2 p) => p.Z < 16 ? 0 : p.Z < 20 ? (p.Z - 16) * 3 : 12;
        var terrain = new Terrain(Area, 2.0, Cliff);
        terrain.LevelTees(new[] { Box(-6, -4, 6, 4) });
        Assert.Equal(12, terrain.HeightAt(new P2(0, 22)), 3);
        Assert.Equal(0, terrain.HeightAt(new P2(0, 14)), 3);
    }

    [Fact]
    public void Mapped_water_beside_a_tee_is_left_as_it_was()
    {
        var terrain = new Terrain(Area, 1.0, p => p.Z * 0.1);
        var pond = Box(-10, 8, 10, 30);
        terrain.Sculpt(Array.Empty<Shape>(), Array.Empty<Shape>(), new Shape[] { pond });
        var level = terrain.WaterLevel(pond);
        Assert.NotNull(level);
        var bed = new[] { new P2(0, 12), new P2(-5, 20), new P2(5, 28) }.Select(terrain.HeightAt).ToArray();

        var tee = Box(-6, -4, 6, 4);   // 4 wu from the pond's bank
        terrain.LevelTees(new[] { tee }, new Shape[] { pond });

        Assert.True(SteepestOn(terrain, tee) < 0.001);
        Assert.Equal(level, terrain.WaterLevel(pond));
        var after = new[] { new P2(0, 12), new P2(-5, 20), new P2(5, 28) }.Select(terrain.HeightAt).ToArray();
        for (int i = 0; i < bed.Length; i++) Assert.Equal(bed[i], after[i], 4);
    }

    [Fact]
    public void A_tee_with_no_mapped_box_gets_a_pad_and_every_tee_played_from_has_one()
    {
        var holes = TestCourse.Holes;
        var pads = TeeGround.Pads(holes);
        foreach (var h in holes)
        {
            Assert.True(TeeGround.DistanceTo(pads, h.Tee) <= -TeeGround.PadRadius + 0.01, $"hole {h.Number}'s tee");
            foreach (var option in TeeBoxes.Colors(h, holes))
                Assert.True(TeeGround.DistanceTo(pads, option.At) <= 0, $"hole {h.Number}'s {option.Name} tee");
        }
    }

    [Fact]
    public void A_mapped_course_built_with_elevation_has_level_tees()
    {
        // The test holes on a 20% slope: every pad comes out flat.
        var holes = TestCourse.Holes;
        var pads = TeeGround.Pads(holes);
        var area = holes.Select(h => h.Bounds).Aggregate((a, b) => a.Union(b)).Expand(60);
        var terrain = new Terrain(area, 2.0, p => p.Z * 0.2 + p.X * 0.05);
        terrain.LevelTees(pads);
        foreach (var pad in pads) Assert.True(SteepestOn(terrain, pad) < 0.001);
    }

    [Fact]
    public void No_tree_stands_near_a_tee_but_the_named_ones()
    {
        var hole = TestCourse.Holes[0];
        var aim = hole.TeeAim - hole.Tee;
        var across = new P2(-aim.Z, aim.X) * (1 / aim.Length);
        // Trees beside the red tee (well out of the camera's clearing round the hole's own tee), near and far.
        var red = TeeBoxes.Colors(hole, new[] { hole })[(int)TeeColor.Red].At;
        var near = new CourseTree(red + across * 9, 12, 3, TreeKind.Single);      // 3 wu off the pad's edge
        var far = new CourseTree(red + across * 60, 12, 3, TreeKind.Single);
        Assert.False(Course.ClearedAroundTee(hole, near.At));
        var course = new Course("Test", new[] { hole })
        {
            Trees = new[] { near, far },
        };
        var standing = course.StandingTrees!;
        Assert.DoesNotContain(near, standing);
        Assert.Contains(far, standing);
        foreach (var t in standing) Assert.True(TeeGround.DistanceTo(course.TeePads, t.At) >= TeeGround.TreeClearance);
    }

    [Fact]
    public void Props_are_moved_back_from_the_tees_but_rope_lines_may_line_one()
    {
        var pads = new Shape[] { Box(-6, -4, 6, 4) };
        var props = new[]
        {
            new PlacedProp(PropKind.Tent, new P2(0, 8), 0, 0, false),
            new PlacedProp(PropKind.RopeLine, new P2(0, 5), 0, 20, true),
            new PlacedProp(PropKind.TvTower, new P2(0, 80), 0, 0, false),
        };
        var placed = LandmarkProps.ClearOfTees(props, pads);
        var (f, r) = PropShapes.Footprint(placed[0]);
        Assert.True(TeeGround.DistanceTo(pads, placed[0].At) >= Math.Sqrt(f * f + r * r) + TeeGround.PropClearance - 0.05);
        Assert.True(placed[0].At.Z > 8, "pushed straight away from the tee");
        Assert.Equal(props[1], placed[1]);
        Assert.Equal(props[2], placed[2]);
    }
}
