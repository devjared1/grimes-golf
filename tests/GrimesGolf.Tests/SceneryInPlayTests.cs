using System.IO.Compression;
using GrimesGolf.Core;
using GrimesGolf.Core.Audio;
using GrimesGolf.Core.Course;
using Xunit;

namespace GrimesGolf.Tests;

/// <summary>
/// Whole shots played into the scenery the regions brought: the sea and great lakes of the land around, the native
/// lies, palms, named trees and clear rings, grandstands. What the player sees and what the ball does must agree.
/// </summary>
public sealed class SceneryInPlayTests
{
    // ---- the sea ---------------------------------------------------------------------------------------------------

    // A coast: land around a course 4.8 km across in 30 m cells, centered on the course's origin, the sea to the east
    // of Z = 300 (the cells from column 90).
    private const int Size = 160;
    private const double Cell = 30;
    private const double Lat0 = 32.5, Lon0 = -80.1;
    private static readonly double PerLat = 111320, PerLon = 111320 * Math.Cos(Lat0 * Math.PI / 180);
    private static readonly GeoFrame Frame = new(Lat0, Lon0, PerLat, PerLon);
    private static readonly double West = Lon0 - Size * Cell / 2 / PerLon, East = Lon0 + Size * Cell / 2 / PerLon;
    private static readonly double South = Lat0 - Size * Cell / 2 / PerLat, North = Lat0 + Size * Cell / 2 / PerLat;
    private const double Shore = 300;

    /// <summary>Course Z of a cover column's middle, and course X of a row's.</summary>
    private static double ZOf(int column) => -Size * Cell / 2 + (column + 0.5) * Cell;
    private static double XOf(int row) => Size * Cell / 2 - (row + 0.5) * Cell;

    /// <summary>
    /// The land around: <paramref name="water"/> says which cells are water (the land cover's class 11) at
    /// <paramref name="level"/> wu above sea level, the rest is pasture <paramref name="land"/> wu up.
    /// </summary>
    private static Horizon Around(Func<double, double, bool> water, double level, double land, Shoreline? shoreline = null)
    {
        var codes = new byte[Size * Size];
        var heights = new double[Size * Size];
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                bool wet = water(XOf(y), ZOf(x));
                codes[y * Size + x] = (byte)(wet ? 11 : 81);
                heights[y * Size + x] = wet ? level : land;
            }
        using var cover = new MemoryStream();
        LandCoverGrid.Save(cover, Size, Size, West, South, East, North, codes, shoreline: shoreline);
        cover.Position = 0;
        double lowest = heights.Min();
        using var dem = new MemoryStream();
        using (var gz = new GZipStream(dem, CompressionLevel.Fastest, leaveOpen: true))
        using (var w = new BinaryWriter(gz))
        {
            w.Write("SQDEM1"u8);
            w.Write(Size); w.Write(Size);
            w.Write(West); w.Write(South); w.Write(East); w.Write(North);
            w.Write((float)lowest);
            for (int y = 0; y < Size; y++)
            {
                int before = 0;
                for (int x = 0; x < Size; x++)
                {
                    int now = (int)Math.Round((heights[y * Size + x] - lowest) * 100);
                    w.Write((short)(now - before));
                    before = now;
                }
            }
        }
        dem.Position = 0;
        return new Horizon(ElevationGrid.Load(dem), LandCoverGrid.Load(cover));
    }

    /// <summary>The course's own ground: <paramref name="land"/> up to Z = 250, a beach falling to <paramref name="level"/> at the shore, flat on out.</summary>
    private static Terrain Ground(double level, double land) => new(new Bounds(new P2(-600, -600), new P2(600, 600)), 2, p =>
    {
        double t = Math.Clamp((p.Z - 250) / (Shore - 250), 0, 1);
        return land + (level - land) * t * t * (3 - 2 * t);
    });

    /// <summary>
    /// A hole toward the coast, its fairway along Z down to the top of the beach (Z = 250) and its green off to the
    /// side, with the course's outline taking in the beach and 100 wu of the sea (Z up to 400); the sea from the land
    /// around, or none.
    /// </summary>
    private static Hole Coastal(SeaSheet? sea) =>
        new Hole(1, "Coastal", 4, Tee: new P2(0, -200), Pin: new P2(150, 200), TeeAim: new P2(0, 50),
            Fairways: [new Strip([new P2(0, -150), new P2(0, 250)], 40)], Greens: [new Ellipse(new P2(150, 200), 12, 12)],
            Bunkers: [], Water: [], Bounds: new Bounds(new P2(-50, -250), new P2(200, 250)))
        {
            Boundary = [new Polygon([new P2(-300, -300), new P2(300, -300), new P2(300, 400), new P2(-300, 400)])],
            Sea = sea,
        };

    private static (Hole Hole, Terrain Ground) Coast()
    {
        var ground = Ground(0, 4);
        var sea = SeaSheet.Find(Around((_, z) => z >= Shore, 0, 4), Frame, ground);
        Assert.NotNull(sea);
        return (Coastal(sea), ground);
    }

    /// <summary>Plays one shot from <paramref name="from"/> along +Z (toward the sea).</summary>
    private static ShotOutcome Play(Hole hole, Terrain ground, P2 from, RangeShot shot, bool putt = false)
    {
        var round = new HoleRound([hole], ground, HouseRules.Strict with { GimmeUnits = 0 });
        round.StartHole(0);
        round.Restore(new HoleRound.State(0, from, hole.LieAt(from), 1, false, null));
        return round.Play(shot, putt, headingRad: Math.PI / 2);
    }

    private static RangeShot Roll(double unitsPerSecond) => new(unitsPerSecond * Units.WorldSpeedToMph, 0, 0, 0, 0, null, null);
    private static readonly RangeShot Driver = new(160, 11.5, 0, 2700, 0, null, null);

    /// <summary>The ground first struck by a flight (its landing), as the game shows it: what flies up, the sound.</summary>
    private static P2 Landing(ShotOutcome o) => new(o.Flight.Points[o.Flight.LandingIndex].X, o.Flight.Points[o.Flight.LandingIndex].Z);

    [Fact]
    public void The_sea_is_found_with_its_surface_where_the_course_has_it_and_covers_only_ground_under_it()
    {
        var (hole, ground) = Coast();
        var sea = hole.Sea!;
        Assert.Equal(SeaSheet.Lift, sea.Top, 2);   // the course's sea is at 0: its surface half a wu above
        Assert.True(sea.Covers(new P2(0, 350)));
        Assert.True(sea.Covers(new P2(0, Shore - 3)));    // the last of the beach, a few cm under
        Assert.False(sea.Covers(new P2(0, 280)));         // the beach above the water, though the sheet runs under it
        Assert.False(sea.Covers(new P2(0, 0)));
        Assert.True(sea.Covers(new P2(0, 2000)));         // beyond the modeled ground, the sea's own cells
        Assert.False(sea.Covers(new P2(0, -2000)));
        // Land at sea level a long way inland is not the sea, however low.
        var lowland = Ground(0, 0.2);
        var none = SeaSheet.Find(Around((_, z) => z >= Shore, 0, 4), Frame, lowland)!;
        Assert.False(none.Covers(new P2(0, -400)));
    }

    [Fact]
    public void A_ball_rolled_down_the_beach_into_the_sea_splashes_in_and_is_replayed()
    {
        var (hole, ground) = Coast();
        var from = new P2(0, 278);
        var o = Play(hole, ground, from, Roll(20), putt: true);
        Assert.Equal(Lie.Water, o.RestLie);
        Assert.Equal(1, o.Penalty);
        Assert.Equal(from, o.NextBall);
        Assert.StartsWith("In the water", o.Message);
        // It stops at the water's edge: never on along the bed under the surface.
        Assert.InRange(o.Rest.Z, 280, Shore + 5);
        Assert.True(ground.HeightAt(o.Rest) < hole.Sea!.Top);

        // Before the sea played, the same roll went on under the water and stopped on the bed as dry ground.
        var dry = Play(hole with { Sea = null }, ground, from, Roll(20), putt: true);
        Assert.NotEqual(Lie.Water, dry.RestLie);
        Assert.True(ground.HeightAt(dry.Rest) < hole.Sea!.Top - 0.4, "the old roll ended under the sheet");
    }

    [Fact]
    public void A_drive_into_the_sea_in_bounds_splashes_where_it_lands_with_the_splash_sound()
    {
        var (hole, ground) = Coast();
        var from = new P2(0, 100);
        var o = Play(hole, ground, from, Driver);
        Assert.Equal(Lie.Water, o.RestLie);
        Assert.Equal(1, o.Penalty);
        var landing = Landing(o);
        Assert.True(landing.Z > Shore);
        Assert.Equal(Lie.Water, hole.LieAt(landing));
        Assert.Equal(SoundEffect.Splash, SoundClips.LandingOn(hole.LieAt(landing)));
        // Stopped where it came down.
        Assert.True(o.Rest.DistanceTo(landing) < 0.5);
        // The splash is drawn on the water, not on the bed half a wu under it.
        Assert.Equal(hole.Sea!.Top, hole.WaterSurfaceAt(landing, ground));
    }

    [Fact]
    public void The_sea_out_of_bounds_is_water_too_with_the_same_penalty()
    {
        var (hole, ground) = Coast();
        var from = new P2(0, 210);
        var o = Play(hole, ground, from, Driver);
        var landing = Landing(o);
        Assert.False(hole.InBounds(landing));
        Assert.Equal(Lie.Water, o.RestLie);
        Assert.Equal(1, o.Penalty);
        Assert.Equal(from, o.NextBall);
        // Without the sea it was out of bounds: the same stroke and distance, only the words (and the splash) differ.
        var dry = Play(hole with { Sea = null }, ground, from, Driver);
        Assert.Equal((Lie.OutOfBounds, 1), (dry.RestLie, dry.Penalty));
        // Out of bounds over land is still out of bounds.
        Assert.Equal(Lie.OutOfBounds, hole.LieAt(new P2(0, -350)));
    }

    [Fact]
    public void The_courses_built_surfaces_play_as_themselves_even_under_the_seas_level()
    {
        // A green and a mapped fairway on ground the sea's surface lies over: they're kept dry (and the sea isn't
        // drawn over them), so a ball there is on the green and the fairway, not in the water.
        var (hole, ground) = Coast();
        var built = hole with
        {
            Greens = [.. hole.Greens, new Ellipse(new P2(0, 340), 10, 10)],
            Fairways = [.. hole.Fairways, new Polygon([new P2(-60, 314), new P2(-20, 314), new P2(-20, 326), new P2(-60, 326)])],
            Bunkers = [new Ellipse(new P2(60, 330), 6, 6)],
        };
        Assert.Equal(Lie.Green, built.LieAt(new P2(0, 340)));
        Assert.Equal(Lie.Fringe, built.LieAt(new P2(0, 351)));
        Assert.Equal(Lie.Fairway, built.LieAt(new P2(-40, 320)));
        Assert.Equal(Lie.Bunker, built.LieAt(new P2(60, 330)));
        Assert.Equal(Lie.Water, built.LieAt(new P2(0, 365)));
        Assert.Null(built.WaterSurfaceAt(new P2(0, 340), ground));
    }

    [Fact]
    public void A_mapped_pond_that_lies_level_keeps_its_own_water_where_the_sea_reaches_over_it()
    {
        // A pond on the last of the beach, where the sea's sheet lies over the ground too: inside its outline the
        // water is the pond's, at its own level (and the sea isn't drawn there: TerrainGround's dry mask).
        var ground = Ground(0, 4);
        var pond = new Polygon([new P2(-20, 284), new P2(20, 284), new P2(20, 294), new P2(-20, 294)]);
        ground.Sculpt([], [], [pond]);
        var sea = SeaSheet.Find(Around((_, z) => z >= Shore, 0, 4), Frame, ground)!;
        var hole = Coastal(sea) with { Water = [pond] };
        var inside = new P2(0, 289);
        Assert.NotNull(ground.WaterLevel(pond));
        Assert.True(sea.Covers(inside));
        Assert.Equal(Lie.Water, hole.LieAt(inside));
        Assert.Equal(ground.WaterLevel(pond), hole.WaterSurfaceAt(inside, ground));
        // Out of it, the sea's.
        Assert.Equal(sea.Top, hole.WaterSurfaceAt(new P2(0, 350), ground));
    }

    [Fact]
    public void A_generated_fairway_doesnt_keep_the_sea_dry()
    {
        // A fairway strip the game drew itself (the map had none) is a guess, not a surface someone built: where it
        // runs under the sea it's water, and the sea is drawn over it.
        var (hole, _) = Coast();
        var guessed = hole with { Fairways = [.. hole.Fairways, new Strip([new P2(-60, 320), new P2(-20, 320)], 12)] };
        Assert.Equal(Lie.Water, guessed.LieAt(new P2(-40, 320)));
        Assert.Equal(Lie.Fairway, guessed.LieAt(new P2(0, 100)));
    }

    [Fact]
    public void A_great_lake_in_the_land_around_plays_as_the_sea_does()
    {
        // A big lake (not touching the survey's edge) 100 wu above sea level, with land 4 wu above it.
        bool Lake(double x, double z) => z >= Shore && z < 2000 && Math.Abs(x) < 1100;
        var ground = Ground(100, 104);
        var lake = SeaSheet.Find(Around(Lake, 100, 104), Frame, ground);
        Assert.NotNull(lake);
        Assert.Equal(100 + SeaSheet.Lift, lake!.Top, 2);
        var hole = Coastal(lake);
        var o = Play(hole, ground, new P2(0, 100), Driver);
        Assert.Equal((Lie.Water, 1), (o.RestLie, o.Penalty));
        Assert.Equal(Lie.Water, hole.LieAt(Landing(o)));
    }

    [Fact]
    public void A_pond_in_the_land_around_is_no_sea_and_plays_as_the_ground()
    {
        // A small pond (well under the size open water has to be) where the course's beach would be.
        bool Pond(double x, double z) => z >= Shore && z < Shore + 150 && Math.Abs(x) < 150;
        var ground = Ground(0, 4);
        Assert.Null(SeaSheet.Find(Around(Pond, 0, 4), Frame, ground));
    }

    [Fact]
    public void A_sea_too_close_to_the_edge_of_the_land_around_is_not_drawn_so_doesnt_play()
    {
        // The land around has to reach well past the modeled ground for any of it, the sea included, to be drawn.
        var big = new Terrain(new Bounds(new P2(-2300, -2300), new P2(2300, 2300)), 20, _ => 0);
        Assert.Null(SeaSheet.Find(Around((_, z) => z >= Shore, 0, 4), Frame, big));
    }

    [Fact]
    public void A_course_with_a_sea_has_it_in_its_fingerprint_and_one_without_keeps_its_own()
    {
        var (hole, ground) = Coast();
        var with = CourseFingerprint.Of([hole], ground);
        var without = CourseFingerprint.Of([hole with { Sea = null }], ground);
        Assert.NotEqual(without, with);
        Assert.Equal(with, CourseFingerprint.Of([hole], ground));
        // A sea at another level plays differently, so prints differently.
        var higher = SeaSheet.Find(Around((_, z) => z >= Shore, 0, 4), Frame, Ground(0.3, 4))!;
        Assert.NotEqual(with, CourseFingerprint.Of([hole with { Sea = higher }], ground));
    }

    // ---- the sea cut by a surveyed shoreline -------------------------------------------------------------------------

    /// <summary>Where the surveyed shore runs (course Z for a course X): a wavy coast 30 wu out from the cover's, which steps along Z = 300.</summary>
    private static double LineZ(double x) => Shore + 30 + 25 * Math.Sin(x / 60);

    /// <summary>The shoreline along <see cref="LineZ"/>, south to north (so the sea, to the east, is on its right), over all the land around.</summary>
    private static Shoreline Line()
    {
        var points = new List<GeoPoint>();
        for (double x = -Size * Cell / 2; x <= Size * Cell / 2; x += 10)
        {
            var p = new P2(x, LineZ(x));
            points.Add(new GeoPoint(Frame.Lat(p), Frame.Lon(p)));
        }
        return new Shoreline("test", null, West, South, East, North, [points]);
    }

    /// <summary>Low ground right down to the sea: 4 wu up inland, falling to sea level by Z = 200 and flat on out, so it's the line that says where the water starts.</summary>
    private static Terrain LowShore() => new(new Bounds(new P2(-600, -600), new P2(600, 600)), 2, p =>
    {
        double t = Math.Clamp((p.Z - 150) / 50, 0, 1);
        return 4 * (1 - t * t * (3 - 2 * t));
    });

    private static SeaSheet Cut(Terrain ground, IReadOnlyList<Shape>? pads = null) =>
        SeaSheet.Find(Around((_, z) => z >= Shore, 0, 4, Line()), Frame, ground, pads)!;

    [Fact]
    public void A_shoreline_puts_the_seas_edge_where_the_line_runs_in_play_and_in_drawing()
    {
        var ground = LowShore();
        var sea = Cut(ground);
        Assert.NotNull(sea.Sea.Line);
        Assert.Equal(SeaSheet.Lift, sea.Top, 2);
        for (double x = -400; x <= 400; x += 37)
        {
            double z = LineZ(x);
            var wet = new P2(x, z + 4);
            var dry = new P2(x, z - 10);
            Assert.True(sea.Covers(wet), $"water just off the line at {wet}");
            Assert.False(sea.Covers(dry), $"land just inside the line at {dry}");
            // What the sea is drawn from says the same (Ocean reads Sea.At and Sea.ShoreAt).
            Assert.True(sea.Sea.At(Frame.Lat(wet), Frame.Lon(wet)));
            Assert.False(sea.Sea.At(Frame.Lat(dry), Frame.Lon(dry)));
            Assert.InRange(sea.Sea.ShoreAt(Frame.Lat(new P2(x, z)), Frame.Lon(new P2(x, z))), -2, 2);
            Assert.InRange(sea.Sea.LineWeightAt(Frame.Lat(wet), Frame.Lon(wet)), 0.99, 1);
        }
        // Inland, and out at sea, it's as it was.
        Assert.False(sea.Covers(new P2(0, 0)));
        Assert.True(sea.Covers(new P2(0, 500)));
        Assert.True(sea.Covers(new P2(0, 2000)));
    }

    [Fact]
    public void Without_a_shoreline_the_sea_is_the_land_covers_as_before()
    {
        // The same coast with no line (a course made before shorelines, or abroad with none found): the shore steps
        // along the cover's cells, and the sheet reaches well inland over ground as low as this.
        var ground = LowShore();
        var cover = SeaSheet.Find(Around((_, z) => z >= Shore, 0, 4), Frame, ground)!;
        Assert.Null(cover.Sea.Line);
        Assert.True(cover.Covers(new P2(0, Shore - 30)));
        Assert.False(Cut(ground).Covers(new P2(0, Shore - 30)));
        // A broken shoreline in the file is no shoreline: the cover's sea, the same to the ball.
        using var file = new MemoryStream();
        LandCoverGrid.Save(file, 2, 2, West, South, East, North, new byte[] { 11, 11, 81, 81 }, shoreline: Line());
        var bytes = Unzip(file.ToArray());
        bytes[bytes.Length - 5] ^= 0xff;   // (a point's last byte)
        bytes = bytes[..^3];               // and cut short
        var broken = LandCoverGrid.Load(new MemoryStream(Zip(bytes)));
        Assert.Null(broken.Shoreline);
        Assert.Equal(LandCover.Water, broken.At(North - 1e-6, West + 1e-6));
    }

    [Fact]
    public void A_shoreline_cut_sea_still_keeps_clear_of_every_tee()
    {
        // A tee built out on the low ground right at the water's edge, half in what the line calls sea.
        var ground = LowShore();
        var tee = new Ellipse(new P2(0, LineZ(0)), 6, 6);
        var sea = Cut(ground, [tee]);
        for (int k = 0; k < 48; k++)
        {
            var dir = new P2(Math.Cos(k * Math.PI / 24), Math.Sin(k * Math.PI / 24));
            for (double r = 0; r <= tee.RadiusX + TeeGround.SeaClearance; r += 1)
                Assert.False(sea.Covers(tee.Center + dir * r), $"sea {r - tee.RadiusX:0} wu from the tee");
        }
        // The rest of the coast is as the line has it, and the sea goes on past the tee.
        Assert.True(sea.Covers(new P2(0, LineZ(0) + tee.RadiusX + TeeGround.SeaClearance + SeaSheet.LineReach + 10)));
        Assert.True(sea.Covers(new P2(200, LineZ(200) + 4)));
    }

    [Fact]
    public void A_ball_on_the_beach_the_line_leaves_dry_stays_there_and_one_past_it_is_in_the_water()
    {
        var ground = LowShore();
        var hole = Coastal(Cut(ground));
        var beach = new P2(0, LineZ(0) - 15);
        Assert.NotEqual(Lie.Water, hole.LieAt(beach));
        Assert.Equal(Lie.Water, (hole with { Sea = SeaSheet.Find(Around((_, z) => z >= Shore, 0, 4), Frame, ground) }).LieAt(beach));
        var o = Play(hole, ground, new P2(0, 100), Driver);
        Assert.Equal((Lie.Water, 1), (o.RestLie, o.Penalty));
        Assert.True(Landing(o).Z > LineZ(Landing(o).X));
        Assert.Equal(hole.Sea!.Top, hole.WaterSurfaceAt(Landing(o), ground));
    }

    [Fact]
    public void A_shoreline_cut_sea_has_its_own_fingerprint()
    {
        var ground = LowShore();
        var hole = Coastal(Cut(ground));
        var cover = Coastal(SeaSheet.Find(Around((_, z) => z >= Shore, 0, 4), Frame, ground));
        Assert.NotEqual(CourseFingerprint.Of([cover], ground), CourseFingerprint.Of([hole], ground));
        Assert.Equal(CourseFingerprint.Of([hole], ground), CourseFingerprint.Of([Coastal(Cut(ground))], ground));
    }

    /// <summary>
    /// A wide beach flown at low tide: 4 wu up inland, falling to <paramref name="atLine"/> at the surveyed line (high
    /// water), then on down a gentle sand flat to the survey's water at 0, 60 wu out from the line, and flat beyond.
    /// With <paramref name="cliff"/>, the land stays 4 wu up to the line and drops straight to the water there.
    /// </summary>
    private static Terrain TidalBeach(double atLine, bool cliff = false) => new(new Bounds(new P2(-600, -600), new P2(600, 600)), 2, p =>
    {
        double d = p.Z - LineZ(p.X);
        if (cliff) return d < 0 ? 4 : d < 3 ? 4 * (1 - d / 3) : 0;
        if (d < -50) return 4;
        if (d < 0) return atLine + (4 - atLine) * (-d / 50);
        return d < 60 ? atLine * (1 - d / 60) : 0;
    });

    [Fact]
    public void On_a_wide_beach_the_water_comes_up_to_the_line_in_play_and_in_drawing()
    {
        // The survey's water is at 0, but the line (high water) runs where the sand is 1.5 up: the sheet is raised to
        // meet the sand at the line, instead of leaving 60 wu of dry flat in front of it.
        var ground = TidalBeach(1.5);
        var sea = Cut(ground);
        Assert.InRange(sea.Top, 1.4, 1.6);
        var hole = Coastal(sea);
        for (double x = -400; x <= 400; x += 37)
        {
            double z = LineZ(x);
            foreach (var wet in new[] { new P2(x, z + 8), new P2(x, z + 30), new P2(x, z + 55) })
            {
                Assert.True(sea.Covers(wet), $"water on the flat at {wet}");
                Assert.True(sea.Sea.At(Frame.Lat(wet), Frame.Lon(wet)));
            }
            Assert.False(sea.Covers(new P2(x, z - 10)), $"the beach above the line at {x:0}");
        }
        // A ball on the flat is in the water, and its splash is drawn on the raised sheet.
        var flat = new P2(0, LineZ(0) + 30);
        Assert.Equal(Lie.Water, hole.LieAt(flat));
        Assert.Equal(sea.Top, hole.WaterSurfaceAt(flat, ground));
        // The same beach without a line keeps the cover's sea at the survey's level.
        Assert.Equal(SeaSheet.Lift, SeaSheet.Find(Around((_, z) => z >= Shore, 0, 4), Frame, ground)!.Top, 2);
    }

    [Fact]
    public void The_sand_between_the_water_and_the_dunes_is_beach()
    {
        var ground = TidalBeach(1.5);
        var sea = Cut(ground);
        var hole = Coastal(sea);
        Assert.True(sea.IsCoast);
        // The sand rises from 1.5 at the line to 4 (2.5 above the water) 50 wu inland, where the flat top begins.
        var sand = new P2(0, LineZ(0) - 25);
        Assert.True(sea.IsBeach(sand));
        Assert.Equal(Lie.Waste, hole.LieAt(sand));
        Assert.False(sea.IsBeach(new P2(0, LineZ(0) - SeaSheet.BeachReach - 10)), "no beach far inland");
        Assert.Equal(Lie.Water, hole.LieAt(new P2(0, LineZ(0) + 30)));
        // None on top of a cliff, nor where only the land cover gives the shore.
        Assert.False(Cut(TidalBeach(0, cliff: true)).IsBeach(sand));
        Assert.False(SeaSheet.Find(Around((_, z) => z >= Shore, 0, 4), Frame, ground)!.IsBeach(sand));
    }

    [Fact]
    public void A_lake_the_map_outlines_has_no_tide_and_no_beach_and_floods_less()
    {
        var line = Line();
        var outline = new Shoreline(SeaSheet.WaterSource, null, line.West, line.South, line.East, line.North, line.Lines);
        var lake = SeaSheet.Find(Around((_, z) => z >= Shore, 0, 4, outline), Frame, TidalBeach(1.5))!;
        Assert.True(lake.IsLake);
        Assert.Equal(SeaSheet.LakeLift, lake.Top, 2);
        Assert.False(lake.IsCoast);
        Assert.False(lake.IsBeach(new P2(0, LineZ(0) - 25)));
    }

    [Fact]
    public void Only_a_beach_raises_the_water_and_never_far()
    {
        // At the foot of a cliff the line says nothing of the tide: the water stays at the survey's level.
        Assert.Equal(SeaSheet.Lift, Cut(TidalBeach(0, cliff: true)).Top, 2);
        // Nor where the sand at the line is no higher than the survey's water.
        Assert.Equal(SeaSheet.Lift, Cut(LowShore()).Top, 2);
        // And a line on ground far above the water (a line put on the wrong ground) raises it only so much.
        var high = Cut(TidalBeach(3.8));
        Assert.Equal(SeaSheet.Lift + SeaSheet.MostRise, high.Top, 2);
        // The raised sheet is in the fingerprint: it plays differently.
        var ground = TidalBeach(1.5);
        Assert.NotEqual(CourseFingerprint.Of([Coastal(Cut(LowShore()))], ground), CourseFingerprint.Of([Coastal(Cut(ground))], ground));
    }

    [Fact]
    public void No_surveyed_tree_stands_in_the_sea_or_at_its_edge_but_a_named_one_does()
    {
        var ground = LowShore();
        var sea = Cut(ground);
        double edge = LineZ(0) - (SeaSheet.LineReach - SeaSheet.LineFade / 2);   // where the water stops on this low shore
        var inland = new CourseTree(new P2(0, LineZ(0) - 40), 12, 4, TreeKind.Single);
        var atEdge = new CourseTree(new P2(0, edge - 1), 12, 4, TreeKind.Single);
        var onLine = new CourseTree(new P2(100, LineZ(100) + 1), 12, 4, TreeKind.Single);
        var offshore = new CourseTree(new P2(-100, LineZ(-100) + 150), 12, 4, TreeKind.Single);
        var named = new P2(50, LineZ(50) + 20);
        var course = new Course("Coast", [Coastal(sea)])
        {
            SharedLayout = true, Frame = Frame, Terrain = ground,
            Trees = [inland, atEdge, onLine, offshore],
            Landmarks = CourseLandmarks.Parse($$"""{ "trees": [{ "species": "sabal-palmetto", "at": [{{Frame.Lat(named):0.0000000}}, {{Frame.Lon(named):0.0000000}}], "height": 10 }] }""", Frame),
        };
        Assert.True(sea.Covers(new P2(0, edge + 1)) && !sea.Covers(new P2(0, edge - 3)), "the water's edge is where the test has it");
        var standing = course.StandingTrees!;
        Assert.Contains(standing, t => t.At == inland.At);
        Assert.DoesNotContain(standing, t => t.At == atEdge.At || t.At == onLine.At || t.At == offshore.At);
        Assert.Contains(standing, t => t.Species != null && t.At.DistanceTo(named) < 0.5);
        // (The standing trees are what is drawn and what a ball meets: one rule for both.)
        Assert.True(course.InSea(onLine.At) && course.InSea(atEdge.At) && !course.InSea(inland.At));
        // The trees the scenery plants where there's no survey keep further off, off the beach.
        Assert.True(course.InSea(new P2(0, edge - 8), SeaSheet.PlantedMargin) && !course.InSea(new P2(0, edge - 8)));
        // Without a sea, nothing is taken out.
        Assert.Equal(4, (course with { Holes = [Coastal(null)] }).StandingTrees!.Count(t => t.Species == null));
    }

    private static byte[] Unzip(byte[] data)
    {
        using var gz = new GZipStream(new MemoryStream(data), CompressionMode.Decompress);
        using var o = new MemoryStream();
        gz.CopyTo(o);
        return o.ToArray();
    }

    private static byte[] Zip(byte[] data)
    {
        using var o = new MemoryStream();
        using (var gz = new GZipStream(o, CompressionLevel.Fastest, leaveOpen: true)) gz.Write(data);
        return o.ToArray();
    }

    // ---- native lies -----------------------------------------------------------------------------------------------

    /// <summary>A flat hole: tee at the origin, a green 400 wu out, nothing mown between, and this ground from 120 to 330 wu.</summary>
    private static Hole Native(NativeGround? kind, NativeGround region = NativeGround.Grass)
    {
        var patch = new Polygon([new P2(120, -60), new P2(330, -60), new P2(330, 60), new P2(120, 60)]);
        return new Hole(1, "Native", 4, Tee: new P2(0, 0), Pin: new P2(400, 0), TeeAim: new P2(250, 0),
            Fairways: [], Greens: [new Ellipse(new P2(400, 0), 12, 12)], Bunkers: [], Water: [],
            Bounds: new Bounds(new P2(-50, -100), new P2(450, 100)))
        {
            Native = region,
            NativeAreas = kind is { } k ? [new NativeArea(k, patch)] : [],
        };
    }

    /// <summary>A mid iron off a tee (the lie it's played from doesn't change), landing about 150 wu out.</summary>
    private static ShotOutcome Iron(Hole hole)
    {
        var round = new HoleRound([hole], null, HouseRules.Strict with { GimmeUnits = 0 });
        round.StartHole(0);
        return round.Play(new RangeShot(118, 16, 0, 5500, 0, null, null), putt: false, headingRad: 0);
    }

    /// <summary>How far the ball went on from where it first came down (wu).</summary>
    private static double Run(ShotOutcome o) => Landing(o).DistanceTo(o.Rest);

    [Theory]
    [InlineData(null, NativeGround.Grass, Lie.DeepRough, "Deep rough", SoundEffect.LandRough)]
    [InlineData(null, NativeGround.Desert, Lie.Desert, "Desert", SoundEffect.LandSand)]
    [InlineData(NativeGround.PineStraw, NativeGround.Grass, Lie.PineStraw, "Pine straw", SoundEffect.LandRough)]
    [InlineData(NativeGround.Sand, NativeGround.Grass, Lie.Waste, "Waste area", SoundEffect.LandSand)]
    [InlineData(NativeGround.Marsh, NativeGround.Grass, Lie.Marsh, "Marsh", SoundEffect.LandRough)]
    public void Each_native_ground_is_its_own_lie_named_and_heard_as_it_is(NativeGround? kind, NativeGround region, Lie lie, string name, SoundEffect sound)
    {
        var hole = Native(kind, region);
        var o = Iron(hole);
        Assert.Equal(lie, hole.LieAt(Landing(o)));
        Assert.Equal(lie, o.RestLie);
        Assert.StartsWith(name + ",", o.Message);
        Assert.Equal(name, HoleRound.LieName(lie));
        Assert.Equal(sound, SoundClips.LandingOn(lie));
        Assert.Equal(0, o.Penalty);
    }

    [Fact]
    public void Each_native_ground_bounces_and_runs_as_its_tuning_says()
    {
        double rough = Run(Iron(Native(null)));
        double desert = Run(Iron(Native(null, NativeGround.Desert)));
        double straw = Run(Iron(Native(NativeGround.PineStraw)));
        double waste = Run(Iron(Native(NativeGround.Sand)));
        double marsh = Run(Iron(Native(NativeGround.Marsh)));
        string runs = $"rough {rough:0.0}, desert {desert:0.0}, pine straw {straw:0.0}, waste {waste:0.0}, marsh {marsh:0.0} wu";
        // The desert floor is hard: it runs furthest. Pine straw takes the pace off the landing but slides on further
        // than rough. Waste sand is sand: short. Marsh stops it nearly where it comes down.
        Assert.True(desert > straw && desert > 3 * Math.Max(rough, 1), runs);
        Assert.True(straw > rough + 1, runs);
        Assert.True(waste < 2 && waste < straw, runs);
        Assert.True(marsh <= rough && marsh <= waste, runs);
        // Played from: waste sand as sand, marsh as deep rough (the lie model's).
        Assert.Equal(GrimesGolf.Physics.LieKind.Sand, CourseGround.ToLieKind(Lie.Waste));
        Assert.Equal(GrimesGolf.Physics.LieKind.DeepRough, CourseGround.ToLieKind(Lie.Marsh));
    }

    // ---- trees and props -------------------------------------------------------------------------------------------

    // One world unit per 0.00001 degree each way, from 33 N 82 W (as the landmarks tests).
    private static readonly GeoFrame Marks = new(33, -82, 100000, 100000);

    private static Hole Open() => new(1, "Open", 4, Tee: new P2(0, 0), Pin: new P2(400, 0), TeeAim: new P2(250, 0),
        Fairways: [new Strip([new P2(20, 0), new P2(390, 0)], 40)], Greens: [new Ellipse(new P2(400, 0), 12, 12)], Bunkers: [], Water: [],
        Bounds: new Bounds(new P2(-50, -100), new P2(450, 100)));

    /// <summary>Plays a shot down the hole on a course with these landmarks (and surveyed trees).</summary>
    private static ShotOutcome Through(string landmarks, RangeShot shot, IReadOnlyList<CourseTree>? surveyed = null, P2? from = null, bool putt = false)
    {
        var hole = Open();
        var course = new Course("Marks", [hole]) { SharedLayout = true, Frame = Marks, Trees = surveyed, Landmarks = CourseLandmarks.Parse(landmarks, Marks) };
        var round = new HoleRound(course.Holes, null, HouseRules.Strict with { GimmeUnits = 0 }) { Trees = course.Obstacles };
        round.StartHole(0);
        if (from is { } at) round.Restore(new HoleRound.State(0, at, hole.LieAt(at), 1, false, null));
        return round.Play(shot, putt, headingRad: 0);
    }

    /// <summary>"at" in a landmarks file for a course point (X north, Z east).</summary>
    private static string At(double x, double z) => $"[{33 + x / 100000:0.000000}, {-82 + z / 100000:0.000000}]";

    /// <summary>A low punch along the hole: under 2 wu high for its first 60 wu.</summary>
    private static readonly RangeShot Punch = new(70, 3, 0, 2500, 0, null, null);

    [Fact]
    public void A_named_tree_in_the_way_stops_a_low_shot_and_a_clear_ring_takes_a_surveyed_one_out()
    {
        string pine = $$"""{ "trees": [{ "species": "loblolly-pine", "at": {{At(30, 0)}}, "height": 20 }] }""";
        var blocked = Through(pine, Punch);
        Assert.NotNull(blocked.Flight.TreeHitIndex);
        Assert.StartsWith("Off a tree", blocked.Message);
        Assert.True(blocked.Rest.X < 32, $"stopped at {blocked.Rest.X:0.0}");

        // A surveyed tree on the line, then the same with a clear ring round it. (Past the forward tees, which keep
        // the trees back from them: TeeGround.TreeClearance.)
        var surveyed = new[] { new CourseTree(new P2(50, 0), 15, 4, TreeKind.Single) };
        Assert.NotNull(Through("{}", Punch, surveyed).Flight.TreeHitIndex);
        string ring = $$"""{ "clear": [[{{At(40, -10)}}, {{At(60, -10)}}, {{At(60, 10)}}, {{At(40, 10)}}]] }""";
        var open = Through(ring, Punch, surveyed);
        Assert.Null(open.Flight.TreeHitIndex);
        Assert.True(open.Rest.X > 60);
    }

    [Fact]
    public void A_ball_passes_under_a_palms_fronds_but_not_through_its_trunk()
    {
        // A named sabal palmetto 14 wu tall, 1.2 wu off the line. A ball 6 wu up passes beside its bare trunk, where
        // a live oak's crown would catch some of them.
        static TreeField Obstacles(string species) => new Course("Marks", [Open()])
        {
            SharedLayout = true, Frame = Marks,
            Landmarks = CourseLandmarks.Parse($$"""{ "trees": [{ "species": "{{species}}", "at": {{At(30, 1.2)}}, "height": 14, "crown": 6 }] }""", Marks),
        }.Obstacles!;
        var level = Enumerable.Range(0, 41).Select(i => new FlightPoint(i * 0.05, i * 2.0, 6 - TreeShape.Sunk, 0)).ToArray();
        var palm = Obstacles("sabal-palmetto");
        var oak = Obstacles("live-oak");
        Assert.All(Enumerable.Range(0, 100), seed => Assert.Null(palm.FirstContact(level, new P2(0, 0), new Random(seed))));
        Assert.True(Enumerable.Range(0, 100).Count(seed => oak.FirstContact(level, new P2(0, 0), new Random(seed)) != null) > 10);

        // Rolled straight at the trunk, the ball comes back off it.
        string onLine = $$"""{ "trees": [{ "species": "sabal-palmetto", "at": {{At(30, 0)}}, "height": 14 }] }""";
        var trunk = Through(onLine, Roll(12), from: new P2(20, 0), putt: true);
        Assert.True(trunk.Rest.X < 30, $"stopped at {trunk.Rest.X:0.0}");
    }

    [Fact]
    public void A_ball_into_a_grandstand_comes_off_it_and_says_so()
    {
        // A 400-seat stand across the line at 60 wu, facing the tee.
        string stand = $$"""{ "props": [{ "kind": "grandstand", "at": {{At(60, 0)}}, "facing": 180, "seats": 400 }] }""";
        var o = Through(stand, Punch);
        Assert.NotNull(o.Flight.TreeHitIndex);
        Assert.StartsWith("Off the grandstand", o.Message);
        Assert.True(o.Rest.X < 60 - PropShapes.StandSize(400).Depth / 2 + 0.5, $"stopped at {o.Rest.X:0.0}");
    }

    [Fact]
    public void A_ball_that_comes_down_on_a_grandstand_is_dropped_clear_of_it()
    {
        // A wedge that comes down on top of the stand: it can't stay up there or inside it, so it's dropped beside
        // it, no nearer the hole, with no penalty (as a temporary immovable obstruction is).
        string stand = $$"""{ "props": [{ "kind": "grandstand", "at": {{At(62, 0)}}, "facing": 180, "seats": 1000 }] }""";
        var props = new Course("Marks", [Open()]) { SharedLayout = true, Frame = Marks, Landmarks = CourseLandmarks.Parse(stand, Marks) }.Obstacles!.Props!;
        int onTop = 0;
        for (int i = 0; i < 12; i++)
        {
            var o = Through(stand, new RangeShot(62 + i, 45, 0, 7000, 0, null, null));
            Assert.False(props.Covers(o.NextBall), $"rests at {o.NextBall} inside the stand: {o.Message}");
            Assert.Equal(0, o.Penalty);
            if (o.Message.Contains("Free relief from the grandstand")) onTop++;
        }
        Assert.True(onTop > 0, "some came down on it");
    }
    // ---- buildings -------------------------------------------------------------------------------------------------

    /// <summary>A house <paramref name="half"/> wu either side of <paramref name="at"/> (a square, or <paramref name="deep"/> wu either side along X).</summary>
    private static CourseBuilding House(P2 at, double half, double? eave = 3, double? top = 6, double? deep = null)
    {
        double hx = deep ?? half;
        return new CourseBuilding(new Polygon([at + new P2(-hx, -half), at + new P2(hx, -half), at + new P2(hx, half), at + new P2(-hx, half)]), eave, top,
            eave == null && top == null ? BuildingHeights.Guessed : BuildingHeights.Lidar);
    }

    private static Course Built(params CourseBuilding[] buildings) => new("Houses", [Open()]) { SharedLayout = true, Frame = Marks, Buildings = buildings };

    /// <summary>Plays a shot down the hole (along +X) on a course with these buildings.</summary>
    private static ShotOutcome Among(Course course, RangeShot shot, P2? from = null, bool putt = false, double heading = 0)
    {
        var round = new HoleRound(course.Holes, course.Terrain, HouseRules.Strict with { GimmeUnits = 0 }) { Trees = course.Obstacles };
        round.StartHole(0);
        if (from is { } at) round.Restore(new HoleRound.State(0, at, course.Holes[0].LieAt(at), 1, false, null));
        return round.Play(shot, putt, headingRad: heading);
    }

    private static bool InsideAny(Course course, P2 p) => course.SolidBuildings.Any(b => b.Footprint.Contains(p));

    [Fact]
    public void A_buildings_shape_is_the_one_drawn_with_its_roof_from_the_eave_to_the_ridge()
    {
        // 20 by 10 on level ground 2 up, walls to 3 and a hipped roof to 6: the ridge runs the long way, 10 long.
        var house = House(new P2(60, 0), 5, deep: 10);
        var shape = BuildingShape.Of(house, _ => 2)!;
        Assert.Equal((2.0, 2.0, 5.0, 8.0), (shape.Low, shape.Floor, shape.Eave, shape.Ridge));
        Assert.False(shape.Flat);
        Assert.Equal(10, shape.RidgeFrom.DistanceTo(shape.RidgeTo), 6);
        Assert.Equal(5, shape.RoofAt(new P2(60, 4.999)), 2);     // at the wall, the eave
        Assert.Equal(8, shape.RoofAt(new P2(60, 0)), 6);         // on the ridge
        Assert.Equal(6.5, shape.RoofAt(new P2(60, 2.5)), 6);     // halfway up the face, a plane
        var (nx, ny, nz) = shape.RoofNormal(new P2(60, 2.5));
        Assert.True(ny > 0.7 && nz > 0.3 && Math.Abs(nx) < 1e-6, $"the face leans toward +Z: {nx:0.00}, {ny:0.00}, {nz:0.00}");
        // A flat roof is level at its top; one with no heights is guessed as the scenery always drew it.
        var flat = BuildingShape.Of(House(new P2(60, 0), 5, 4, 4.4), _ => 0)!;
        Assert.True(flat.Flat);
        Assert.Equal(4.4 + BuildingShape.FlatRoofLift, flat.RoofAt(new P2(61, 1)), 6);
        var guessed = BuildingShape.Of(House(new P2(60, 0), 5, null, null), _ => 0)!;
        Assert.Equal(3.0, guessed.Eave, 6);
        Assert.Equal(3.0 + 10 * 0.28, guessed.Ridge, 6);
    }

    [Fact]
    public void A_low_shot_into_a_wall_comes_back_off_it_and_says_so()
    {
        // A house across the line 60 wu out: the punch is under 2 wu high there, so it meets the wall.
        var course = Built(House(new P2(60, 0), 6));
        var o = Among(course, Punch);
        Assert.NotNull(o.Flight.TreeHitIndex);
        Assert.True(o.Flight.PropHit, "it sounds like something solid");
        Assert.StartsWith("Off a building", o.Message);
        Assert.True(o.Rest.X < 54, $"stopped at {o.Rest.X:0.0}, in front of the wall");
        Assert.All(o.Flight.Points, p => Assert.False(InsideAny(course, new P2(p.X, p.Z)) && p.Y < 5.9, $"the path went into the house at {p}"));
        // Without the house the same shot runs on past it.
        Assert.True(Among(Built(), Punch).Rest.X > 66);
    }

    [Fact]
    public void A_ball_rolled_into_a_wall_bounces_back_off_it()
    {
        var course = Built(House(new P2(30, 0), 5));
        var o = Among(course, Roll(8), from: new P2(15, 0), putt: true);
        Assert.StartsWith("Off a building", o.Message);
        Assert.InRange(o.Rest.X, 10, 25);
        Assert.False(InsideAny(course, o.Rest));
    }

    [Fact]
    public void A_high_shot_flies_over_a_house()
    {
        // A 7-iron is far above a one-storey house 60 wu out.
        var course = Built(House(new P2(60, 0), 6));
        var o = Among(course, new RangeShot(118, 16, 0, 5500, 0, null, null));
        Assert.Null(o.Flight.TreeHitIndex);
        Assert.True(o.Rest.X > 120);
    }

    [Fact]
    public void A_ball_that_comes_down_on_a_roof_bounces_off_it_or_is_dropped_clear_and_never_rests_inside()
    {
        // A big flat-roofed clubhouse and a pitched house beside it, both across the line: wedges of every length come
        // down on them.
        var flat = House(new P2(70, -12), 14, 4, 4.3, deep: 14);
        var pitched = House(new P2(70, 14), 8, 3, 7);
        var course = Built(flat, pitched);
        int offRoof = 0, relief = 0;
        for (int i = 0; i < 16; i++)
        {
            foreach (double aim in new[] { -0.17, 0.2 })
            {
                var o = Among(course, new RangeShot(55 + i * 1.5, 42, 0, 7500, 0, null, null), heading: aim);
                Assert.False(InsideAny(course, o.NextBall), $"rests at {o.NextBall} in a building: {o.Message}");
                Assert.Equal(0, o.Penalty);
                if (o.Message.StartsWith("Off a building")) offRoof++;
                if (o.Message.Contains("Free relief from the building")) relief++;
                // Whatever it did, the path never went through a wall or a roof.
                foreach (var p in o.Flight.Points)
                {
                    var at = new P2(p.X, p.Z);
                    foreach (var b in course.SolidBuildings)
                        if (b.Footprint.Contains(at)) Assert.True(p.Y >= BuildingShape.Of(b, _ => 0)!.RoofAt(at) - 0.05, $"inside at {p}");
                }
            }
        }
        Assert.True(offRoof > 4, $"{offRoof} came off a building");
        Assert.True(relief > 0, "some came to rest on the flat roof and were dropped clear");
    }

    [Fact]
    public void A_ball_on_a_pitched_roof_rolls_off_it()
    {
        // Wedges onto a steep roof (24 by 12, the ridge along X at Z = 0 from X = 54 to 66, the long face leaning to +Z
        // at 40 degrees): each that comes down on that face runs down it, off the eave and onto the ground on that
        // side. None stays up there.
        var course = Built(House(new P2(60, 0), 6, 3, 8, deep: 12));
        int onRoof = 0;
        for (int i = 0; i < 12; i++)
        {
            var o = Among(course, new RangeShot(44 + i * 2, 50, 0, 9000, 0, null, null), from: new P2(20, 3));
            Assert.False(InsideAny(course, o.NextBall));
            Assert.DoesNotContain("Free relief", o.Message);
            if (!o.Message.StartsWith("Off a building")) continue;
            var first = o.Flight.Points[o.Flight.TreeHitIndex!.Value];
            // (One into the end wall, or onto the hip at an end, which leans the other way.)
            if (first.Y < 3.5 || first.X < 55 || first.X > 65) continue;
            onRoof++;
            Assert.True(o.Rest.Z > 6, $"ran off the face it came down on: rests at {o.Rest}");
        }
        Assert.True(onRoof > 1, $"{onRoof} came down on the long face");
    }

    [Fact]
    public void A_ball_that_rests_on_the_roof_of_a_building_out_of_bounds_is_out_of_bounds()
    {
        // A big flat roof straddling the boundary (the hole's bounds end at Z = 100); balls come to rest up there.
        var roof = House(new P2(60, 100), 20, 3, 3.2, deep: 20);
        var course = Built(roof);
        int outside = 0;
        var seen = new List<string>();
        for (int i = 0; i < 10; i++)
        {
            var o = Among(course, new RangeShot(100 + i * 4, 45, 0, 8000, 0, null, null), heading: Math.Atan2(108, 60));
            Assert.False(InsideAny(course, o.NextBall), o.Message);
            if (o.Penalty == 1 && o.RestLie == Lie.OutOfBounds && InsideAny(course, o.Rest)) outside++;
            seen.Add($"{o.Rest} {o.RestLie} {o.Message}");
        }
        Assert.True(outside > 0, "some came to rest on the roof out of bounds and were played again: " + string.Join(" | ", seen));
    }

    [Fact]
    public void A_building_out_over_the_water_isnt_drawn_or_played()
    {
        var pond = new Polygon([new P2(100, -30), new P2(140, -30), new P2(140, 30), new P2(100, 30)]);
        var boathouse = House(new P2(120, 0), 4);
        var course = new Course("Pond", [Open() with { Water = [pond] }]) { SharedLayout = true, Frame = Marks, Buildings = [boathouse, House(new P2(60, 0), 6)] };
        Assert.Single(course.SolidBuildings);
        Assert.Single(course.Obstacles!.Buildings!.Shapes);
        // Not on a course drawn hole by hole.
        Assert.Empty((course with { SharedLayout = false }).SolidBuildings);
    }

    [Fact]
    public void The_buildings_that_play_are_in_the_fingerprint_and_a_course_without_keeps_its_own()
    {
        var hole = Open();
        string none = CourseFingerprint.Of([hole], null);
        Assert.Equal(none, CourseFingerprint.Of(new Course("Houses", [hole]) { SharedLayout = true }));
        string one = CourseFingerprint.Of(Built(House(new P2(60, 0), 6)));
        Assert.NotEqual(none, one);
        Assert.Equal(one, CourseFingerprint.Of(Built(House(new P2(60, 0), 6))));
        Assert.NotEqual(one, CourseFingerprint.Of(Built(House(new P2(60, 0), 6, 3, 7))));    // taller
        Assert.NotEqual(one, CourseFingerprint.Of(Built(House(new P2(61, 0), 6))));          // moved
        // What the online round compares (the holes played, the ground, the trees and the buildings) is the same.
        var course = Built(House(new P2(60, 0), 6));
        Assert.Equal(CourseFingerprint.Of(course), CourseFingerprint.Of(course.Holes, course.Terrain, course.Trees, buildings: course.SolidBuildings));
    }
}
