using System.Globalization;
using System.IO.Compression;
using System.Text;
using GrimesGolf.Core.Course;
using Xunit;

namespace GrimesGolf.Tests;

/// <summary>
/// Which surveyed trees are conifers, filled into the tree survey from the land cover when a course is made
/// (<see cref="TreeSurvey.MarkConifers"/>): how it's read, old and new, and that it changes how a course plays only
/// through the course's own trees file.
/// </summary>
public sealed class TreeKindTests : IDisposable
{
    private static CoursePack DeerRun => CourseLibrary.All.Single(e => e.Pack.Id == "deer-run").Pack;

    private readonly string _root = Path.Combine(Path.GetTempPath(), "grimes-treekind-" + Guid.NewGuid().ToString("N"));

    public TreeKindTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private CoursePack Copy(string name, params string[] files)
    {
        string folder = Path.Combine(_root, name);
        Directory.CreateDirectory(folder);
        foreach (var file in files.Append(CoursePack.ManifestFile).Append(CoursePack.MapFile))
            File.Copy(Path.Combine(DeerRun.Folder, file), Path.Combine(folder, file));
        return CoursePack.Read(folder);
    }

    private static byte[] Gz(string text)
    {
        using var ms = new MemoryStream();
        using (var gz = new GZipStream(ms, CompressionLevel.Fastest, leaveOpen: true)) gz.Write(Encoding.UTF8.GetBytes(text));
        return ms.ToArray();
    }

    private static string Gunzip(byte[] data)
    {
        using var gz = new GZipStream(new MemoryStream(data), CompressionMode.Decompress);
        using var r = new StreamReader(gz);
        return r.ReadToEnd();
    }

    /// <summary>A land cover grid of one code everywhere around a point.</summary>
    private static LandCoverGrid Uniform(byte code, double lat = 34.4, double lon = -87.3)
    {
        var codes = Enumerable.Repeat(code, 100).ToArray();
        using var ms = new MemoryStream();
        LandCoverGrid.Save(ms, 10, 10, lon - 0.0015, lat - 0.0015, lon + 0.0015, lat + 0.0015, codes);
        ms.Position = 0;
        return LandCoverGrid.Load(ms);
    }

    private const string OldSurvey =
        "# Trees from USGS 3DEP lidar.\n" +
        "lat,lon,height_m,crown_m,cluster,kind\n" +
        "34.4000000,-87.3000000,20.0,3.0,0,single\n" +
        "34.4001000,-87.3001000,15.0,6.0,1,group\n";

    private const string NewSurvey =
        "# Trees from USGS 3DEP lidar.\n" +
        "# conifer = 1 a conifer, 0 a broadleaf, empty to go by its shape.\n" +
        "lat,lon,height_m,crown_m,cluster,kind,conifer\n" +
        "34.4000000,-87.3000000,20.0,3.0,0,single,1\n" +
        "34.4001000,-87.3001000,15.0,6.0,1,group,0\n" +
        "34.4002000,-87.3002000,12.0,4.0,2,dense,\n";

    [Fact]
    public void AnOldSurveySaysNothingOfConifers()
    {
        var trees = TreeSurvey.Load(new MemoryStream(Gz(OldSurvey)));
        Assert.Equal(2, trees.Count);
        Assert.All(trees, t => Assert.Null(t.Conifer));
        Assert.Equal(new TreeSurvey.Tree(34.4, -87.3, 20, 3, TreeKind.Single), trees[0]);
    }

    [Fact]
    public void ANewSurveySaysWhichTreesAreConifers()
    {
        var trees = TreeSurvey.Load(new MemoryStream(Gz(NewSurvey)));
        Assert.Equal(new bool?[] { true, false, null }, trees.Select(t => t.Conifer));
        Assert.Equal((12.0, 4.0, TreeKind.Dense), (trees[2].Height, trees[2].Crown, trees[2].Kind));
    }

    // The first lines of the files tools/fetch-canopy.py writes from NOAA's coastal lidar and from C-CAP's canopy.
    private const string NoaaSurvey =
        "# Trees from NOAA coastal lidar, Digital Coast dataset 6209 (2015) (public domain, U.S. government). Credit: Lidar: NOAA Office for Coastal Management, Digital Coast (dataset 6209, 2015).\n" +
        "lat,lon,height_m,crown_m,cluster,kind\n" +
        "34.4000000,-87.3000000,20.0,3.0,0,single\n";

    private const string EstimatedSurvey =
        "# Trees estimated from NOAA C-CAP high resolution (1 m) tree canopy (public domain, U.S. government). Credit: Tree canopy: NOAA Office for Coastal Management, C-CAP High Resolution Land Cover.\n" +
        "# estimated: no lidar covers the box, so positions are spread over the canopy's outline and heights come from a regional default of 18 world units, not measured.\n" +
        "# crown_m = crown radius; trees with the same cluster touch; kind: single, group (2-5), dense (6+).\n" +
        "lat,lon,height_m,crown_m,cluster,kind\n" +
        "34.4000000,-87.3000000,20.6,4.0,0,dense\n" +
        "34.4000600,-87.3000000,15.1,2.5,0,dense\n";

    [Fact]
    public void SurveysFromNoaaLidarAndCcapCanopyReadAsAnyOther()
    {
        var noaa = TreeSurvey.Load(new MemoryStream(Gz(NoaaSurvey)));
        Assert.Equal(new TreeSurvey.Tree(34.4, -87.3, 20, 3, TreeKind.Single), Assert.Single(noaa));
        var estimated = TreeSurvey.Load(new MemoryStream(Gz(EstimatedSurvey)));
        Assert.Equal(new[] { (20.6, 4.0), (15.1, 2.5) }, estimated.Select(t => (t.Height, t.Crown)));
        Assert.All(estimated, t => Assert.Equal(TreeKind.Dense, t.Kind));
    }

    /// <summary>
    /// Marking conifers (the course tool's trees-kind, run on every course as it's made) keeps the lines that say where
    /// the trees came from: NOAA's courtesy credit, and the mark that C-CAP's trees are estimated, not measured.
    /// </summary>
    [Fact]
    public void MarkingConifersKeepsTheCreditAndTheEstimatedMark()
    {
        foreach (var survey in new[] { NoaaSurvey, EstimatedSurvey })
        {
            using var output = new MemoryStream();
            TreeSurvey.MarkConifers(new MemoryStream(Gz(survey)), output, Uniform(42));
            var lines = Gunzip(output.ToArray()).Split('\n');
            foreach (var comment in survey.Split('\n').Where(l => l.StartsWith('#')))
                Assert.Contains(comment, lines);
            Assert.Contains("lat,lon,height_m,crown_m,cluster,kind,conifer", lines);
        }
    }

    /// <summary>The reader in versions of the app from before the conifer column, as it was (TreeSurvey.Load).</summary>
    private static List<(double Lat, double Lon, double Height, double Crown, TreeKind Kind)> OldLoad(Stream stream)
    {
        using var gz = new GZipStream(stream, CompressionMode.Decompress);
        using var reader = new StreamReader(gz);
        var trees = new List<(double, double, double, double, TreeKind)>();
        bool header = false;
        int lineNo = 0;
        double Num(string s) => double.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
        while (reader.ReadLine() is { } line)
        {
            lineNo++;
            if (line.Length == 0 || line[0] == '#') continue;
            if (!header)
            {
                if (!line.StartsWith("lat,lon,height_m,crown_m", StringComparison.Ordinal)) throw new InvalidDataException("Not a trees CSV.");
                header = true;
                continue;
            }
            var f = line.Split(',');
            if (f.Length < 6) throw new InvalidDataException($"Trees CSV line {lineNo} has {f.Length} fields.");
            var kind = f[5] switch
            {
                "single" => TreeKind.Single,
                "group" => TreeKind.Group,
                "dense" => TreeKind.Dense,
                _ => throw new InvalidDataException($"Trees CSV line {lineNo}: unknown kind '{f[5]}'."),
            };
            trees.Add((Num(f[0]), Num(f[1]), Num(f[2]), Num(f[3]), kind));
        }
        if (!header) throw new InvalidDataException("Not a trees CSV.");
        return trees;
    }

    [Fact]
    public void OlderVersionsOfTheAppReadANewSurvey()
    {
        var old = OldLoad(new MemoryStream(Gz(NewSurvey)));
        var now = TreeSurvey.Load(new MemoryStream(Gz(NewSurvey)));
        Assert.Equal(now.Select(t => (t.Lat, t.Lon, t.Height, t.Crown, t.Kind)), old);

        // And Deer Run's trees, marked from its own land cover.
        var marked = new MemoryStream();
        using (var input = File.OpenRead(Path.Combine(DeerRun.Folder, CoursePack.TreesFile)))
            TreeSurvey.MarkConifers(input, marked, LandCoverGrid.Load(File.OpenRead(Path.Combine(DeerRun.Folder, CoursePack.HorizonCoverFile))));
        var oldMarked = OldLoad(new MemoryStream(marked.ToArray()));
        var plain = TreeSurvey.Load(File.OpenRead(Path.Combine(DeerRun.Folder, CoursePack.TreesFile)));
        Assert.Equal(plain.Select(t => (t.Lat, t.Lon, t.Height, t.Crown, t.Kind)), oldMarked);
    }

    [Fact]
    public void MarkingKeepsEveryOtherLineAndCanBeDoneAgain()
    {
        var once = new MemoryStream();
        var c = TreeSurvey.MarkConifers(new MemoryStream(Gz(OldSurvey)), once, Uniform(42));
        Assert.Equal(2, c.Total);
        var twice = new MemoryStream();
        TreeSurvey.MarkConifers(new MemoryStream(once.ToArray()), twice, Uniform(42));
        string text = Gunzip(once.ToArray());
        Assert.Equal(text, Gunzip(twice.ToArray()));
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("# Trees from USGS 3DEP lidar.", lines[0]);
        Assert.Equal("lat,lon,height_m,crown_m,cluster,kind,conifer", lines[2]);
        Assert.StartsWith("34.4000000,-87.3000000,20.0,3.0,0,single,", lines[3]);
        Assert.StartsWith("34.4001000,-87.3001000,15.0,6.0,1,group,", lines[4]);
    }

    /// <summary>Trees spread over a small square, each with a crown this share of its height.</summary>
    private static IEnumerable<(double Lat, double Lon)> Spots(int n = 2000)
    {
        for (int i = 0; i < n; i++) yield return (34.4 + (i % 50 - 25) * 0.00002, -87.3 + (i / 50 - 20) * 0.00002);
    }

    private static double ConiferShare(byte code, double slender) =>
        Spots().Select(p => TreeSurvey.ChooseConifer(p.Lat, p.Lon, 20, 20 * slender, Uniform(code))).Average(c => c == true ? 1.0 : 0.0);

    [Fact]
    public void EvergreenForestIsMostlyConifersAndDeciduousMostlyBroadleaves()
    {
        // An even guess from the crown alone (crown 0.31 of the height)...
        Assert.InRange(ConiferShare(42, 0.31), 0.83, 0.95);
        Assert.InRange(ConiferShare(41, 0.31), 0.05, 0.17);
        // ...and the crown still counts: a very slender one in deciduous forest is still a conifer about half the time,
        // a broad one in evergreen forest a broadleaf about half the time.
        Assert.InRange(ConiferShare(41, 0.1), 0.4, 0.6);
        Assert.InRange(ConiferShare(42, 0.6), 0.4, 0.6);
        Assert.True(ConiferShare(42, 0.15) > ConiferShare(42, 0.4));
    }

    [Fact]
    public void MixedForestAndOpenGroundLeaveTheTreeToItsShape()
    {
        foreach (byte code in new byte[] { 43, 21, 22, 71, 81, 90, 11 })
            Assert.All(Spots(200), p => Assert.Null(TreeSurvey.ChooseConifer(p.Lat, p.Lon, 20, 5, Uniform(code))));
    }

    [Fact]
    public void TheChoiceIsTheSameEveryTime()
    {
        var cover = Uniform(42);
        var first = Spots(300).Select(p => TreeSurvey.ChooseConifer(p.Lat, p.Lon, 18, 5, cover)).ToList();
        for (int i = 0; i < 3; i++) Assert.Equal(first, Spots(300).Select(p => TreeSurvey.ChooseConifer(p.Lat, p.Lon, 18, 5, cover)));
    }

    [Fact]
    public void CoverThatCantTellEvergreenFromDeciduousIsntUsed()
    {
        Assert.Null(TreeSurvey.WhyNotFromCover(Uniform(42), Region.Mountain));
        Assert.NotNull(TreeSurvey.WhyNotFromCover(Uniform(42), Region.Hawaii));
        Assert.NotNull(TreeSurvey.WhyNotFromCover(Uniform(42), Region.Tropical));
        using var ms = new MemoryStream();
        LandCoverGrid.Save(ms, 1, 1, -1, -1, 1, 1, new byte[] { 41 }, "© ESA WorldCover project 2021");
        ms.Position = 0;
        Assert.NotNull(TreeSurvey.WhyNotFromCover(LandCoverGrid.Load(ms), Region.Northeast));
    }

    /// <summary>Deer Run's folder with its trees marked from its own land cover.</summary>
    private CoursePack Marked(string name, LandCoverGrid? cover = null, bool withHorizon = true)
    {
        var pack = withHorizon
            ? Copy(name, CoursePack.GroundFile, CoursePack.HorizonFile, CoursePack.HorizonCoverFile)
            : Copy(name, CoursePack.GroundFile);
        cover ??= LandCoverGrid.Load(File.OpenRead(Path.Combine(DeerRun.Folder, CoursePack.HorizonCoverFile)));
        using var input = File.OpenRead(Path.Combine(DeerRun.Folder, CoursePack.TreesFile));
        using var output = File.Create(Path.Combine(pack.Folder, CoursePack.TreesFile));
        TreeSurvey.MarkConifers(input, output, cover);
        return pack;
    }

    [Fact]
    public void MarkedTreesPlayFromTheTreesFileAndTheLandAroundStillChangesNothing()
    {
        var with = Marked("with").Load();
        var without = Marked("without", withHorizon: false).Load();
        Assert.Null(without.Horizon!.Value);
        Assert.Equal(CourseFingerprint.Of(without), CourseFingerprint.Of(with));
        // The marks are in what plays: some of Deer Run's trees stand in forest the cover calls evergreen or deciduous.
        Assert.Contains(with.Trees!, t => t.Conifer != null);
        Assert.NotEqual(HorizonTests.DeerRunFingerprint, CourseFingerprint.Of(with));
        // And a tree marked a conifer is one, to the ball as well.
        Assert.All(with.Trees!.Where(t => t.Conifer != null), t => Assert.Equal(t.Conifer, TreeShape.IsConifer(t)));
    }

    [Fact]
    public void ASurveyWhoseColumnSaysNothingPlaysAsItDidWithout()
    {
        // Pasture all round: every tree's mark is empty, so Deer Run keeps its fingerprint.
        var pack = Marked("pasture", Uniform(81, 34.43, -87.31));
        Assert.Equal(HorizonTests.DeerRunFingerprint, CourseFingerprint.Of(pack.Load()));
    }

    [Fact]
    public void TheFingerprintMarksATreesKindOnlyWhereTheSurveySaysIt()
    {
        var tree = new CourseTree(new P2(10, 20), 15, 4, TreeKind.Single);
        string plain = CourseFingerprint.Of([], null, [tree]);
        Assert.NotEqual(plain, CourseFingerprint.Of([], null, [tree with { Conifer = true }]));
        Assert.NotEqual(plain, CourseFingerprint.Of([], null, [tree with { Conifer = false }]));
        Assert.NotEqual(CourseFingerprint.Of([], null, [tree with { Conifer = true }]), CourseFingerprint.Of([], null, [tree with { Conifer = false }]));
    }
}
