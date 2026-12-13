using System.IO.Compression;
using GrimesGolf.Core.Course;
using Xunit;

namespace GrimesGolf.Tests;

/// <summary>
/// The coast as a surveyed line (<see cref="Shoreline"/>): kept after a <c>horizon.cover</c>'s cells, joined from the
/// pieces a survey hands over, and turned to run with the water on its right. (How it cuts the sea in play and drawing
/// is in <see cref="SceneryInPlayTests"/>.)
/// </summary>
public sealed class ShorelineTests
{
    private const double West = -80.2, South = 32.4, East = -80.0, North = 32.6;

    private static Shoreline Sample(string? credit = "Shoreline: NOAA") => new("NOAA CUSP", credit, West, South, East, North,
    [
        [new GeoPoint(32.41234567, -80.12345678), new GeoPoint(32.4130001, -80.1230009), new GeoPoint(32.5, -80.1)],
        [new GeoPoint(32.55, -80.05), new GeoPoint(32.551, -80.049)],
    ]);

    private static byte[] Cover(string? credit, Shoreline? shoreline)
    {
        using var s = new MemoryStream();
        LandCoverGrid.Save(s, 2, 2, West, South, East, North, new byte[] { 11, 81, 11, 81 }, credit, shoreline);
        return s.ToArray();
    }

    private static byte[] Unzip(byte[] data)
    {
        using var gz = new GZipStream(new MemoryStream(data), CompressionMode.Decompress);
        using var o = new MemoryStream();
        gz.CopyTo(o);
        return o.ToArray();
    }

    [Theory]
    [InlineData("ESA WorldCover")]
    [InlineData(null)]
    public void A_shoreline_is_kept_after_the_covers_cells_and_read_back(string? coverCredit)
    {
        var line = Sample();
        var cover = LandCoverGrid.Load(new MemoryStream(Cover(coverCredit, line)));
        Assert.Equal(coverCredit, cover.Credit);
        var back = cover.Shoreline!;
        Assert.Equal("NOAA CUSP", back.Source);
        Assert.Equal("Shoreline: NOAA", back.Credit);
        Assert.Equal((West, South, East, North), (back.West, back.South, back.East, back.North));
        Assert.Equal(2, back.Lines.Count);
        for (int l = 0; l < 2; l++)
        {
            Assert.Equal(line.Lines[l].Count, back.Lines[l].Count);
            for (int k = 0; k < line.Lines[l].Count; k++)
            {
                Assert.Equal(line.Lines[l][k].Lat, back.Lines[l][k].Lat, 6);
                Assert.Equal(line.Lines[l][k].Lon, back.Lines[l][k].Lon, 6);
            }
        }
        // Written again from what was read, it's the same file.
        using var again = new MemoryStream();
        cover.Save(again);
        Assert.Equal(Unzip(Cover(coverCredit, line)), Unzip(again.ToArray()));
    }

    [Fact]
    public void Versions_from_before_shorelines_still_find_the_credit_where_they_look_for_it()
    {
        // They read the cells, then a credit if the next six bytes say CREDIT, and stop: the credit stays first, and
        // without one the shoreline's tag is no credit to them.
        int cells = 6 + 8 + 32 + 4;
        var credited = Unzip(Cover("ESA WorldCover", Sample()));
        Assert.Equal("CREDIT"u8.ToArray(), credited[cells..(cells + 6)]);
        var plain = Unzip(Cover(null, Sample()));
        Assert.Equal("SHORE1"u8.ToArray(), plain[cells..(cells + 6)]);
        // And a cover with no shoreline is as it always was.
        Assert.Equal(cells, Unzip(Cover(null, null)).Length);
        Assert.Null(LandCoverGrid.Load(new MemoryStream(Cover(null, null))).Shoreline);
    }

    [Fact]
    public void A_shoreline_with_no_credit_of_its_own_adds_none()
    {
        var cover = LandCoverGrid.Load(new MemoryStream(Cover(null, Sample(credit: null))));
        Assert.Null(cover.Shoreline!.Credit);
        Assert.Null(cover.Credit);
    }

    [Fact]
    public void Pieces_cut_by_tiles_and_running_either_way_are_joined_into_one_line()
    {
        var a = new GeoPoint(32.50, -80.10);
        var b = new GeoPoint(32.51, -80.10);
        var c = new GeoPoint(32.52, -80.11);
        var d = new GeoPoint(32.53, -80.11);
        var e = new GeoPoint(32.54, -80.12);
        var pieces = new IReadOnlyList<GeoPoint>[]
        {
            [c, new GeoPoint(b.Lat + 1e-6, b.Lon)],   // backwards, and its end a few cm from the next one's
            [new GeoPoint(c.Lat, c.Lon + 1e-6), d, e],
            [a, b],
            [new GeoPoint(32.58, -80.0), new GeoPoint(32.59, -80.0)],   // nowhere near the others
            [new GeoPoint(32.57, -80.0)],                               // one point is no line
        };
        var lines = Shoreline.Join(pieces);
        Assert.Equal(2, lines.Count);
        var joined = lines.Single(l => l.Count > 2);
        Assert.Equal(5, joined.Count);
        // In order along the coast, whichever end it starts from.
        if (joined[0] != a) joined.Reverse();
        Assert.Equal(new[] { a, d, e }, new[] { joined[0], joined[3], joined[4] });
        Assert.True(Math.Abs(joined[1].Lat - b.Lat) < 2e-6 && Math.Abs(joined[2].Lon - c.Lon) < 2e-6);
    }

    [Fact]
    public void Lines_are_turned_to_run_with_the_water_on_their_right_and_ones_the_cover_cant_place_are_dropped()
    {
        // The sea to the east of a meridian (the cover's cells), and a frame at its middle.
        const int size = 100;
        var codes = new byte[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                codes[y * size + x] = (byte)(x >= 60 ? 11 : 81);
        using var s = new MemoryStream();
        double lat0 = (South + North) / 2, lon0 = (West + East) / 2;
        double perLat = 111320, perLon = 111320 * Math.Cos(lat0 * Math.PI / 180);
        // (The box 3 km across: 30 m cells.)
        double w = lon0 - 1500 / perLon, e = lon0 + 1500 / perLon, so = lat0 - 1500 / perLat, no = lat0 + 1500 / perLat;
        LandCoverGrid.Save(s, size, size, w, so, e, no, codes);
        s.Position = 0;
        var frame = new GeoFrame(lat0, lon0, perLat, perLon);
        var horizon = new Horizon(Flat(size, w, so, e, no), LandCoverGrid.Load(s));
        var sea = Sea.Find(horizon, frame)!;
        double shoreLon = w + 60.0 / size * (e - w);

        var southward = new GeoPoint[] { new(lat0 + 0.005, shoreLon + 0.0001), new(lat0 - 0.005, shoreLon - 0.0001) };
        var northward = southward.Reverse().ToArray();
        var inland = new GeoPoint[] { new(lat0 + 0.002, w + 0.003), new(lat0 + 0.002, w + 0.004), new(lat0 + 0.001, w + 0.004), new(lat0 + 0.002, w + 0.003) };
        var kept = Shoreline.Oriented([southward, northward, inland], sea, frame);
        Assert.Equal(2, kept.Count);
        // Both now run north, the sea (east) on their right.
        Assert.All(kept, l => Assert.True(l[^1].Lat > l[0].Lat));
    }

    /// <summary>The sea east of a meridian 300 m east of the frame's middle (the cover's 30 m cells), on flat ground.</summary>
    private static (Sea Sea, GeoFrame Frame, double ShoreLon) Meridian()
    {
        const int size = 100;
        var codes = new byte[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                codes[y * size + x] = (byte)(x >= 60 ? 11 : 81);
        using var s = new MemoryStream();
        double lat0 = (South + North) / 2, lon0 = (West + East) / 2;
        double perLat = 111320, perLon = 111320 * Math.Cos(lat0 * Math.PI / 180);
        double w = lon0 - 1500 / perLon, e = lon0 + 1500 / perLon, so = lat0 - 1500 / perLat, no = lat0 + 1500 / perLat;
        LandCoverGrid.Save(s, size, size, w, so, e, no, codes);
        s.Position = 0;
        var frame = new GeoFrame(lat0, lon0, perLat, perLon);
        return (Sea.Find(new Horizon(Flat(size, w, so, e, no), LandCoverGrid.Load(s)), frame)!, frame, w + 0.6 * (e - w));
    }

    [Fact]
    public void A_beach_joined_on_to_a_creek_far_inland_is_still_kept_where_its_the_beach()
    {
        // Joining a survey's pieces runs the beach on up a creek's banks, which the cover can't tell apart: as one
        // line, the creek would outvote the beach.
        var (sea, frame, shoreLon) = Meridian();
        double lat0 = frame.Lat(new P2(0, 0));
        var line = new GeoPoint[]
        {
            new(lat0 - 0.005, shoreLon), new(lat0 + 0.005, shoreLon),       // the beach, northward, the sea on its right
            new(lat0 + 0.005, shoreLon - 0.014),                            // a creek's one bank, 1.3 km inland
            new(lat0 + 0.0052, shoreLon - 0.0141), new(lat0 + 0.0052, shoreLon - 0.004),   // and back down its other
        };
        var kept = Shoreline.Oriented([line], sea, frame);
        var beach = Assert.Single(kept, l => l.All(p => Math.Abs(p.Lon - shoreLon) < 0.0005));
        Assert.True(beach[^1].Lat > beach[0].Lat);
        Assert.True(beach[^1].Lat - beach[0].Lat > 0.008);
    }

    [Fact]
    public void Past_the_end_of_a_line_that_stops_the_covers_shore_stands()
    {
        // A line 40 m west of the cover's shore (the sea reaches further in than its cells say), along only the south
        // half of it.
        var (sea, frame, shoreLon) = Meridian();
        double lat0 = frame.Lat(new P2(0, 0));
        double lineLon = shoreLon - 40 / frame.UnitsPerDegreeLon;
        var line = new Shoreline("test", null, West, South, East, North,
            [new GeoPoint[] { new(lat0 - 0.006, lineLon), new(lat0, lineLon) }]);
        var cut = sea.WithShoreline(line, frame, new Bounds(new P2(-1200, -1200), new P2(1200, 1200)));
        double ShoreAt(double lat, double metersWest) => cut.ShoreAt(lat, shoreLon - metersWest / frame.UnitsPerDegreeLon);
        double CoverAt(double lat, double metersWest) => cut.CoverShoreAt(lat, shoreLon - metersWest / frame.UnitsPerDegreeLon);
        // Beside the line, 20 m inland of the cover's shore is water, and 60 m is land.
        Assert.True(ShoreAt(lat0 - 0.003, 20) > 10);
        Assert.True(ShoreAt(lat0 - 0.003, 60) < -10);
        // Well past its end it's the cover's shore, with no fan of the line's sides spread out over the water.
        foreach (double west in new[] { -60.0, -20, 20, 60 })
            Assert.Equal(CoverAt(lat0 + 0.002, west), ShoreAt(lat0 + 0.002, west), 3);
        Assert.Equal(0, cut.LineWeightAt(lat0 + 0.002, shoreLon), 3);
    }

    /// <summary>A flat .dem at sea level over the box.</summary>
    private static ElevationGrid Flat(int size, double w, double s, double e, double n)
    {
        using var dem = new MemoryStream();
        using (var gz = new GZipStream(dem, CompressionLevel.Fastest, leaveOpen: true))
        using (var bw = new BinaryWriter(gz))
        {
            bw.Write("SQDEM1"u8);
            bw.Write(size); bw.Write(size);
            bw.Write(w); bw.Write(s); bw.Write(e); bw.Write(n);
            bw.Write(0f);
            for (int k = 0; k < size * size; k++) bw.Write((short)0);
        }
        dem.Position = 0;
        return ElevationGrid.Load(dem);
    }
}
