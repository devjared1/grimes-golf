using System.IO.Compression;
using GrimesGolf.Core.Course;
using Xunit;

namespace GrimesGolf.Tests;

/// <summary>The land around a course: its files, and that they change nothing about how the course plays but by its sea.</summary>
public sealed class HorizonTests : IDisposable
{
    /// <summary>
    /// Deer Run as it plays (see <see cref="CourseFingerprint"/>). Scenery must never change this: PCs compare it before an online round.
    /// (It changed from fd5b40dbeac9e662 when tees were built level: that changes the ground played on.)
    /// </summary>
    internal const string DeerRunFingerprint = "e29403f370f9a8ef";

    private static CoursePack DeerRun => CourseLibrary.All.Single(e => e.Pack.Id == "deer-run").Pack;

    private readonly string _root = Path.Combine(Path.GetTempPath(), "grimes-horizon-" + Guid.NewGuid().ToString("N"));

    public HorizonTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    /// <summary>A copy of Deer Run's folder holding only these files (the manifest and map always).</summary>
    private CoursePack Copy(string name, params string[] files)
    {
        string folder = Path.Combine(_root, name);
        Directory.CreateDirectory(folder);
        foreach (var file in files.Append(CoursePack.ManifestFile).Append(CoursePack.MapFile))
            File.Copy(Path.Combine(DeerRun.Folder, file), Path.Combine(folder, file));
        return CoursePack.Read(folder);
    }

    private static byte[] Cover(int width, int height, double west, double south, double east, double north, byte[] codes, string? credit = null)
    {
        using var ms = new MemoryStream();
        LandCoverGrid.Save(ms, width, height, west, south, east, north, codes, credit);
        return ms.ToArray();
    }

    [Fact]
    public void LandCoverIsReadBackCellByCell()
    {
        // Two rows, north first: water and forest, then pasture and a town.
        var grid = LandCoverGrid.Load(new MemoryStream(Cover(2, 2, -87.4, 34.0, -87.2, 34.2, new byte[] { 11, 41, 81, 22 })));
        Assert.Equal((2, 2), (grid.Width, grid.Height));
        Assert.Equal(LandCover.Water, grid.At(34.15, -87.35));
        Assert.Equal(LandCover.Forest, grid.At(34.15, -87.25));
        Assert.Equal(LandCover.Pasture, grid.At(34.05, -87.35));
        Assert.Equal(LandCover.Developed, grid.At(34.05, -87.25));
        // Beyond the edges: the nearest cell.
        Assert.Equal(LandCover.Water, grid.At(35, -88));
        Assert.Equal(LandCover.Developed, grid.At(33, -87));
    }

    [Fact]
    public void ACreditAfterTheCellsIsReadAndNeedNotBeThere()
    {
        string credit = "Copernicus DEM © DLR e.V.\n© ESA WorldCover project 2021";
        var with = LandCoverGrid.Load(new MemoryStream(Cover(2, 1, -150, 61, -149, 62, new byte[] { 11, 42 }, credit)));
        Assert.Equal(credit, with.Credit);
        Assert.Equal(LandCover.Evergreen, with.At(61.5, -149.2));
        Assert.Null(LandCoverGrid.Load(new MemoryStream(Cover(2, 1, -150, 61, -149, 62, new byte[] { 11, 42 }))).Credit);
        // Something else after the cells, or a credit cut short: no credit, and the cells as they are.
        var junk = Gunzip(Cover(2, 1, -150, 61, -149, 62, new byte[] { 11, 42 }, credit));
        var odd = LandCoverGrid.Load(new MemoryStream(Gzip([.. junk[..^4]])));
        Assert.Null(odd.Credit);
        Assert.Equal(LandCover.Water, odd.At(61.5, -149.8));
    }

    [Fact]
    public void ACoursesCreditNamesTheSourcesOfItsLandAround()
    {
        var plain = Copy("plain", CoursePack.HorizonFile, CoursePack.HorizonCoverFile);
        Assert.Equal(OsmCourse.Credit, plain.Load().Credit);

        var credited = Copy("credited", CoursePack.HorizonFile);
        File.WriteAllBytes(Path.Combine(credited.Folder, CoursePack.HorizonCoverFile),
            Cover(2, 1, -87.4, 34.0, -87.2, 34.2, new byte[] { 41, 81 }, "© ESA WorldCover project 2021"));
        Assert.Equal($"{OsmCourse.Credit}\n© ESA WorldCover project 2021", credited.Load().Credit);
    }

    [Theory]
    [InlineData(11, LandCover.Water)]
    [InlineData(12, LandCover.Ice)]
    [InlineData(21, LandCover.Developed)]
    [InlineData(24, LandCover.Developed)]
    [InlineData(31, LandCover.Barren)]
    [InlineData(41, LandCover.Forest)]
    [InlineData(42, LandCover.Evergreen)]
    [InlineData(43, LandCover.Forest)]
    [InlineData(52, LandCover.Shrub)]
    [InlineData(71, LandCover.Grass)]
    [InlineData(81, LandCover.Pasture)]
    [InlineData(82, LandCover.Crops)]
    [InlineData(90, LandCover.Wetland)]
    [InlineData(95, LandCover.Wetland)]
    [InlineData(0, LandCover.Unknown)]
    [InlineData(250, LandCover.Unknown)]
    public void NlcdCodesBecomeKindsOfLand(int code, LandCover kind) => Assert.Equal(kind, LandCoverGrid.FromNlcd(code));

    [Fact]
    public void ABadLandCoverFileIsRefused()
    {
        Assert.Throws<InvalidDataException>(() => LandCoverGrid.Load(new MemoryStream(Gzip("NOTCOV"u8.ToArray()))));
        // Edges the wrong way round.
        Assert.Throws<InvalidDataException>(() => LandCoverGrid.Load(new MemoryStream(Cover(1, 1, -87.2, 34.0, -87.4, 34.2, new byte[] { 41 }))));
        // Cut short.
        var whole = Cover(4, 4, -87.4, 34.0, -87.2, 34.2, new byte[16]);
        Assert.ThrowsAny<Exception>(() => LandCoverGrid.Load(new MemoryStream(Gzip(Gunzip(whole)[..^5]))));
    }

    private static byte[] Gzip(byte[] bytes)
    {
        using var ms = new MemoryStream();
        using (var gz = new GZipStream(ms, CompressionLevel.Fastest)) gz.Write(bytes);
        return ms.ToArray();
    }

    private static byte[] Gunzip(byte[] bytes)
    {
        using var gz = new GZipStream(new MemoryStream(bytes), CompressionMode.Decompress);
        using var ms = new MemoryStream();
        gz.CopyTo(ms);
        return ms.ToArray();
    }

    [Fact]
    public void DeerRunComesWithTheLandAroundIt()
    {
        var course = CourseLibrary.All.Single(e => e.Pack.Id == "deer-run").Load();
        var horizon = course.Horizon!.Value!;
        var frame = course.Frame!.Value;
        // Kilometers of land on every side of the modeled ground, and what covers it.
        var area = course.Terrain!.Area;
        var h = horizon.Heights;
        Assert.True(frame.Point(h.South, h.West).X < area.Min.X - 3000 && frame.Point(h.South, h.West).Z < area.Min.Z - 3000);
        Assert.True(frame.Point(h.North, h.East).X > area.Max.X + 3000 && frame.Point(h.North, h.East).Z > area.Max.Z + 3000);
        Assert.NotNull(horizon.Cover);
        // The coarse survey and the course's own agree about the ground where they overlap (to a few world units).
        foreach (var p in new[] { area.Center, area.Min + new P2(50, 50), area.Max - new P2(50, 50) })
            Assert.InRange(h.At(frame.Lat(p), frame.Lon(p)) - course.Terrain.Datum - course.Terrain.HeightAt(p), -4, 4);
        // And the frame turns latitude and longitude back into the same course point.
        var q = frame.Point(frame.Lat(new P2(123, -456)), frame.Lon(new P2(123, -456)));
        Assert.Equal(123, q.X, 6);
        Assert.Equal(-456, q.Z, 6);
    }

    /// <remarks>
    /// With one exception: the sea. Where the land around has open water that the game draws over the course's own
    /// ground (<see cref="SeaSheet"/>), that ground is water to the ball, since a ball that goes where the player sees
    /// the sea must splash, not roll on along the bed under it. So a course with a sea plays by its horizon files, and
    /// its fingerprint holds the sea (<see cref="CourseFingerprint"/>; see <see cref="SceneryInPlayTests"/>). Deer Run,
    /// inland, has none: everything else
    /// in its land around is scenery, and its fingerprint is the same with it and without.
    /// </remarks>
    [Fact]
    public void TheLandAroundACourseDoesntChangeHowItPlays()
    {
        var with = Copy("with", CoursePack.GroundFile, CoursePack.TreesFile, CoursePack.HorizonFile, CoursePack.HorizonCoverFile).Load();
        var without = Copy("without", CoursePack.GroundFile, CoursePack.TreesFile).Load();
        Assert.NotNull(with.Horizon!.Value);
        Assert.Null(without.Horizon!.Value);
        Assert.All(with.Holes, h => Assert.Null(h.Sea));
        Assert.Equal(CourseFingerprint.Of(without), CourseFingerprint.Of(with));
        Assert.Equal(DeerRunFingerprint, CourseFingerprint.Of(with));
    }

    [Fact]
    public void ACourseStillLoadsWhenItsHorizonFilesAreBroken()
    {
        var pack = Copy("broken");
        File.WriteAllText(Path.Combine(pack.Folder, CoursePack.HorizonFile), "not a dem");
        File.WriteAllText(Path.Combine(pack.Folder, CoursePack.HorizonCoverFile), "not a cover");
        Assert.Null(pack.Load().Horizon!.Value);

        // Good heights with a broken cover file: the land is still drawn, without its colors.
        var half = Copy("half", CoursePack.HorizonFile);
        File.WriteAllText(Path.Combine(half.Folder, CoursePack.HorizonCoverFile), "not a cover");
        var horizon = half.Load().Horizon!.Value!;
        Assert.Null(horizon.Cover);
    }

    [Fact]
    public void APublishedCourseCarriesItsHorizon()
    {
        var pack = Copy("publish", CoursePack.HorizonFile, CoursePack.HorizonCoverFile);
        var entry = CourseStore.Publish(pack, pack.Load(), Path.Combine(_root, "out"));
        using var zip = ZipFile.OpenRead(Path.Combine(_root, "out", entry.File));
        Assert.Contains(zip.Entries, e => e.FullName == CoursePack.HorizonFile);
        Assert.Contains(zip.Entries, e => e.FullName == CoursePack.HorizonCoverFile);
    }
}
