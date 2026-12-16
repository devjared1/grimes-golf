using System.IO.Compression;
using GrimesGolf.Core.Course;
using Xunit;

namespace GrimesGolf.Tests;

/// <summary>Open water in the land around a course (scenery only): which water is the sea, where its shore is, and its bed.</summary>
public sealed class SeaTests
{
    private const int Size = 120;
    private const double Cell = 30;
    private const double South = 32.5, West = -80.1;
    private static readonly double PerLat = 111320, PerLon = 111320 * Math.Cos(South * Math.PI / 180);
    private static readonly double North = South + Size * Cell / PerLat, East = West + Size * Cell / PerLon;
    private static readonly GeoFrame Frame = new(South, West, PerLat, PerLon);

    private static double Lat(int row) => North - (row + 0.5) * (North - South) / Size;
    private static double Lon(int column) => West + (column + 0.5) * (East - West) / Size;

    /// <summary>
    /// A square of land 3.6 km across in 30 m cells, with <paramref name="code"/> giving each cell's land cover
    /// (column from the west, row from the north) and <paramref name="height"/> its surveyed height.
    /// </summary>
    private static Horizon Land(Func<int, int, int> code, Func<int, int, double> height)
    {
        var codes = new byte[Size * Size];
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
                codes[y * Size + x] = (byte)code(x, y);
        using var cover = new MemoryStream();
        LandCoverGrid.Save(cover, Size, Size, West, South, East, North, codes);
        cover.Position = 0;

        // The .dem format: heights above the lowest, in hundredths, each the change from the cell to its west.
        double lowest = double.MaxValue;
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
                lowest = Math.Min(lowest, height(x, y));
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
                    int now = (int)Math.Round((height(x, y) - lowest) * 100);
                    w.Write((short)(now - before));
                    before = now;
                }
            }
        }
        dem.Position = 0;
        return new Horizon(ElevationGrid.Load(dem), LandCoverGrid.Load(cover));
    }

    private const int Water = 11, Pasture = 81, NoData = 0;

    /// <summary>Land to the west at 4 wu, the sea east of column 70 at 0.</summary>
    private static Horizon Coast() => Land((x, _) => x >= 70 ? Water : Pasture, (x, _) => x >= 70 ? 0 : 4);

    [Fact]
    public void TheSeaIsFoundWithItsLevelAndShore()
    {
        var sea = Sea.Find(Coast(), Frame)!;
        Assert.NotNull(sea);
        Assert.Equal(0, sea.Level, 2);
        Assert.True(sea.IsSea(100, 60));
        Assert.False(sea.IsSea(30, 60));
        Assert.True(sea.At(Lat(60), Lon(100)));
        // Distance from the shore: about 300 wu ten cells out, the same inland with a minus, nothing at the shore.
        Assert.InRange(sea.Shore(80, 60), 270, 330);
        Assert.InRange(sea.Shore(59, 60), -330, -270);
        Assert.InRange(sea.ShoreAt(Lat(60), West + 70 * (East - West) / Size), -8, 8);
        // Half the land around a point on the shore is water; far inland none of it is.
        Assert.InRange(sea.Open(70, 60), 0.4, 0.6);
        Assert.Equal(0, sea.Open(10, 60), 3);
    }

    [Fact]
    public void TheSeaIsKeptBackFromATeeByTheShore()
    {
        var sea = Sea.Find(Coast(), Frame)!;
        // A tee right on the shore (column 70 is the first of the sea), a little way into the water; another far inland.
        var shore = Frame.Point(Lat(60), West + 70 * (East - West) / Size);
        var onShore = new Ellipse(shore + new P2(0, 5), TeeGround.PadRadius, TeeGround.PadRadius);
        var inland = new Ellipse(Frame.Point(Lat(60), Lon(20)), TeeGround.PadRadius, TeeGround.PadRadius);
        Assert.True(TeeGround.SeaDistance(sea, Frame, onShore) < 0, "the sea was over the tee");

        var kept = TeeGround.ClearOfTees(sea, Frame, new Shape[] { onShore, inland });
        Assert.True(TeeGround.SeaDistance(kept, Frame, onShore) >= TeeGround.SeaClearance, $"{TeeGround.SeaDistance(kept, Frame, onShore):0} wu");
        // Only round the tee: along the coast the shore is where it was, and the sea is the same out to sea.
        Assert.InRange(kept.ShoreAt(Lat(10), West + 70 * (East - West) / Size), -8, 8);
        Assert.True(kept.IsSea(100, 60));
        Assert.Equal(sea.ShoreAt(Lat(10), Lon(50)), kept.ShoreAt(Lat(10), Lon(50)), 1);
    }

    [Fact]
    public void ThePondAndTheRiverAreNotTheSea()
    {
        // A pond a few hundred wu across, in the middle of the land.
        Assert.Null(Sea.Find(Land((x, y) => Math.Abs(x - 60) < 6 && Math.Abs(y - 60) < 6 ? Water : Pasture, (_, _) => 50), Frame));
        // A river 240 wu wide from one edge of the survey to the other: plenty of cells, but nowhere far from a bank.
        Assert.Null(Sea.Find(Land((x, _) => Math.Abs(x - 60) < 4 ? Water : Pasture, (_, _) => 50), Frame));
        // A reservoir too small to count unless it left the survey, and it doesn't.
        Assert.Null(Sea.Find(Land((x, y) => Math.Abs(x - 60) < 20 && Math.Abs(y - 60) < 20 ? Water : Pasture, (_, _) => 50), Frame));
        // Water that steps down a hillside isn't standing water.
        Assert.Null(Sea.Find(Land((x, _) => x >= 70 ? Water : Pasture, (_, y) => y / 4.0), Frame));
        // No water at all.
        Assert.Null(Sea.Find(Land((_, _) => Pasture, (_, _) => 50), Frame));
    }

    [Fact]
    public void ABigLakeIsOpenWaterAtItsOwnHeight()
    {
        var sea = Sea.Find(Land((x, y) => Math.Abs(x - 60) < 35 && Math.Abs(y - 60) < 35 ? Water : Pasture,
            (x, y) => Math.Abs(x - 60) < 35 && Math.Abs(y - 60) < 35 ? 176.8 : 190), Frame)!;
        Assert.NotNull(sea);
        Assert.Equal(176.8, sea.Level, 1);
        Assert.True(sea.IsSea(60, 60));
    }

    [Fact]
    public void OnlyTheSeaIsSeaWhenThereIsAPondToo()
    {
        var sea = Sea.Find(Land((x, y) => x >= 70 || (Math.Abs(x - 30) < 5 && Math.Abs(y - 30) < 5) ? Water : Pasture, (x, _) => x >= 70 ? 0 : 4), Frame)!;
        Assert.True(sea.IsSea(100, 30));
        Assert.False(sea.IsSea(30, 30));
        Assert.True(sea.Shore(30, 30) < -300);
    }

    [Fact]
    public void WhereTheLandCoverEndsOutAtSeaIsSea()
    {
        // The national survey stops a little offshore: nothing mapped east of column 100.
        var sea = Sea.Find(Land((x, _) => x >= 100 ? NoData : x >= 70 ? Water : Pasture, (x, _) => x >= 70 ? 0 : 4), Frame)!;
        Assert.True(sea.IsSea(110, 60));
        Assert.True(sea.Shore(110, 60) > 600);
        // But nothing mapped inland, away from the sea, stays land.
        var inland = Sea.Find(Land((x, y) => x < 10 && y < 10 ? NoData : x >= 70 ? Water : Pasture, (x, _) => x >= 70 ? 0 : 4), Frame)!;
        Assert.False(inland.IsSea(5, 5));
    }

    [Fact]
    public void TheSeaIsStillFoundWhereItWasSurveyedInPatchesATideApart()
    {
        // Half the sea flattened at 0 and the rest at -1.5, with a strip of nonsense far above both.
        var horizon = Land((x, _) => x >= 70 ? Water : Pasture, (x, y) => x < 70 ? 4 : y < 8 ? 12.5 : y < 70 ? 0 : -1.5);
        var sea = Sea.Find(horizon, Frame)!;
        Assert.NotNull(sea);
        Assert.Equal(0, sea.Level, 2);
        // The bed lies under the surface everywhere out on the water, the nonsense included.
        foreach (int row in new[] { 3, 40, 100 })
            Assert.True(sea.Bed(Lat(row), Lon(100), horizon.Heights.At(Lat(row), Lon(100))) < sea.Level - 1);
    }

    [Fact]
    public void TheBedFallsAwayFromTheShoreAndTheLandIsLeftAlone()
    {
        var horizon = Coast();
        var sea = Sea.Find(horizon, Frame)!;
        double Bed(int column, double step = 0) => sea.Bed(Lat(60), Lon(column), horizon.Heights.At(Lat(60), Lon(column)), step);
        // Inland the surveyed height comes back untouched.
        Assert.Equal(4, Bed(30), 6);
        Assert.Equal(4, Bed(60, step: 1.5), 6);
        // Out on the water it is under the surface, deeper further out, and no deeper once past the shelf.
        Assert.True(Bed(72) < 0);
        Assert.True(Bed(74) < Bed(72));
        Assert.Equal(-Sea.ShelfWidth * Sea.ShelfSlope, Bed(90), 3);
        Assert.Equal(Bed(90), Bed(110), 3);
        // A step lowers all of it that much more.
        Assert.Equal(Bed(90) - 1.5, Bed(90, step: 1.5), 3);
    }

    [Fact]
    public void TheShoreCanBeDrawnAgainFromABetterSurvey()
    {
        var sea = Sea.Find(Coast(), Frame)!;
        // The course's own survey says the beach runs five cells further out along the middle rows, and knows nothing elsewhere.
        var redrawn = sea.Redrawn((lat, lon) => lat < Lat(50) && lat > Lat(70) ? lon > Lon(74) + 1e-9 : null);
        Assert.False(redrawn.IsSea(72, 60));
        Assert.True(redrawn.IsSea(76, 60));
        Assert.True(redrawn.Shore(72, 60) < 0);
        // Away from those rows the shore is where it was, and so is the level.
        Assert.True(redrawn.IsSea(72, 20));
        Assert.Equal(sea.Shore(100, 10), redrawn.Shore(100, 10), 1);
        Assert.Equal(sea.Level, redrawn.Level);
        // The first sea is unchanged.
        Assert.True(sea.IsSea(72, 60));
    }

    [Fact]
    public void DeerRunHasNoSea()
    {
        var course = CourseLibrary.All.Single(e => e.Pack.Id == "deer-run").Load();
        Assert.Null(Sea.Find(course.Horizon!.Value!, course.Frame!.Value));
    }
}
