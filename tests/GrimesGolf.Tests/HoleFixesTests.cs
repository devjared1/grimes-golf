using System.Globalization;
using System.Text;
using GrimesGolf.Core.Course;
using Xunit;

namespace GrimesGolf.Tests;

/// <summary>A course's hand-made corrections to its holes' order and pars (<see cref="HoleFixes"/>, course.json's holeFixes).</summary>
public sealed class HoleFixesTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "grimesgolf-holefixes-" + Guid.NewGuid().ToString("N"));

    public HoleFixesTests() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); } catch (IOException) { }
    }

    /// <summary>Six holes in a row running north, each mapped as hole <c>place + 1</c>, par 4 but hole 3 (a par 3).</summary>
    private static string Map()
    {
        var osm = new StringBuilder("<osm>");
        for (int i = 0; i < 6; i++)
        {
            string Lat(double v) => v.ToString("0.0000", CultureInfo.InvariantCulture);
            osm.Append($"<node id=\"{2 * i + 1}\" lat=\"{Lat(34 + i * 0.004)}\" lon=\"-87.0\"/>");
            osm.Append($"<node id=\"{2 * i + 2}\" lat=\"{Lat(34 + i * 0.004 + 0.003)}\" lon=\"-87.0\"/>");
            osm.Append($"<way id=\"{100 + i}\"><nd ref=\"{2 * i + 1}\"/><nd ref=\"{2 * i + 2}\"/><tag k=\"golf\" v=\"hole\"/><tag k=\"ref\" v=\"{i + 1}\"/><tag k=\"par\" v=\"{(i == 2 ? 3 : 4)}\"/></way>");
        }
        return osm.Append("</osm>").ToString();
    }

    private CoursePack Pack(string? fixes)
    {
        File.WriteAllText(Path.Combine(_folder, CoursePack.MapFile), Map());
        File.WriteAllText(Path.Combine(_folder, CoursePack.ManifestFile),
            $"{{\"id\": \"fixed\", \"name\": \"Fixed\", \"version\": 2{(fixes == null ? "" : $", \"{HoleFixes.Key}\": {fixes}")}}}");
        return CoursePack.Read(_folder);
    }

    private static Course Load(CoursePack pack) => pack.Load();

    [Fact]
    public void A_course_without_fixes_plays_as_mapped()
    {
        var course = Load(Pack(null));
        Assert.Equal(Enumerable.Range(1, 6), course.Holes.Select(h => h.Number));
        Assert.Equal(new[] { 4, 4, 3, 4, 4, 4 }, course.Holes.Select(h => h.Par));
        Assert.Equal("", Pack(null).FixesText);
    }

    [Fact]
    public void The_order_renumbers_the_holes_and_the_par_follows_the_hole_as_played()
    {
        var plain = Load(Pack(null));
        var course = Load(Pack("{\"order\": [4, 5, 6, 1, 2, 3], \"par\": {\"2\": 5}, \"why\": \"Nines swapped.\"}"));
        Assert.Equal(Enumerable.Range(1, 6), course.Holes.Select(h => h.Number));
        // Hole 1 is the map's hole 4 (its tee where that one's is), and so on round.
        Assert.Equal(plain.Holes[3].Tee, course.Holes[0].Tee);
        Assert.Equal(plain.Holes[0].Tee, course.Holes[3].Tee);
        Assert.Equal(plain.Holes[2].Pin, course.Holes[5].Pin);
        // The map's par 3 (its hole 3) is now hole 6; hole 2 as played (the map's 5) is a par 5 by the fix.
        Assert.Equal(new[] { 4, 5, 4, 4, 4, 3 }, course.Holes.Select(h => h.Par));
        Assert.Contains(course.Notes, n => n.Contains("fixed order") && n.Contains("Nines swapped."));
        Assert.Contains(course.Notes, n => n.Contains("Hole 2's par is 5"));
        // It plays differently, so the fingerprint changes.
        Assert.NotEqual(CourseFingerprint.Of(plain), CourseFingerprint.Of(course));
    }

    [Fact]
    public void An_order_that_doesnt_name_every_hole_once_is_passed_over()
    {
        foreach (var bad in new[] { "[1, 2, 3]", "[1, 1, 2, 3, 4, 5]", "[1, 2, 3, 4, 5, 9]", "[1, 2, 3, 4, 5, 6, 7]", "[\"a\", 2, 3, 4, 5, 6]" })
        {
            var course = Load(Pack($"{{\"order\": {bad}, \"par\": {{\"1\": 5}}}}"));
            Assert.Equal(new[] { 5, 4, 3, 4, 4, 4 }, course.Holes.Select(h => h.Par));   // (the par still holds)
            Assert.Equal(Load(Pack(null)).Holes.Select(h => h.Tee), course.Holes.Select(h => h.Tee));
        }
    }

    [Fact]
    public void Entries_that_cant_be_read_are_left_out_and_a_course_never_fails_to_load_over_them()
    {
        Assert.Null(HoleFixes.Parse(""));
        Assert.Null(HoleFixes.Parse("{}"));
        Assert.Null(HoleFixes.Parse("{\"par\": {\"1\": 9, \"x\": 4, \"2\": \"5\"}}"));   // (par 9, a hole that isn't a number, and a par that isn't one)
        Assert.Null(HoleFixes.Parse("not json"));
        var fixes = HoleFixes.Parse("{\"par\": {\"3\": 4, \"18\": 7}, \"why\": \"Tagged wrong.\"}");
        Assert.NotNull(fixes);
        Assert.Equal(new Dictionary<int, int> { [3] = 4 }, fixes.Pars);
        Assert.Equal("Tagged wrong.", fixes.Why);

        // A par for a hole the course doesn't have is noted and passed over.
        var course = Load(Pack("{\"par\": {\"9\": 5}}"));
        Assert.Equal(new[] { 4, 4, 3, 4, 4, 4 }, course.Holes.Select(h => h.Par));
        Assert.Contains(course.Notes, n => n.Contains("hole 9"));
    }

    [Fact]
    public void A_ref_that_names_the_clubs_course_as_well_still_numbers_the_hole()
    {
        // ("16 - #2" is the 16th of the No. 2 course: the holes mapped here from the far end back.)
        string map = Map();
        for (int i = 1; i <= 6; i++) map = map.Replace($"<tag k=\"ref\" v=\"{i}\"/>", $"<tag k=\"ref\" v=\"{7 - i} - #2\"/>");
        var course = OsmCourse.Load(new MemoryStream(Encoding.UTF8.GetBytes(map)));
        Assert.Equal(new[] { 4, 4, 4, 3, 4, 4 }, course.Holes.Select(h => h.Par));
        Assert.Equal(Load(Pack(null)).Holes.Select(h => h.Tee).Reverse(), course.Holes.Select(h => h.Tee));
        Assert.DoesNotContain(course.Notes, n => n.Contains("has no number"));
    }

    [Fact]
    public void An_app_that_doesnt_know_the_key_reads_the_course_as_before()
    {
        // What an older app does: reads the manifest by the keys it knows. A pack without the fixes is the course as mapped.
        var pack = Pack("{\"order\": [4, 5, 6, 1, 2, 3]}") with { FixesText = "" };
        Assert.Equal(CourseFingerprint.Of(Load(Pack(null))), CourseFingerprint.Of(Load(pack)));
    }
}

/// <summary>Tee markers take the color the card names the tees by (<see cref="FittedTee.MarkerColors"/>).</summary>
public sealed class MarkerPaintTests
{
    private static string[] Words(string? name) => MarkerPaint.Of(name).Select(p => p.Word).ToArray();

    [Fact]
    public void A_tee_sets_name_gives_its_colors()
    {
        Assert.Equal(new[] { "black" }, Words("Black"));
        Assert.Equal(new[] { "gold" }, Words("Gold (L)"));
        Assert.Equal(new[] { "blue" }, Words("Royal Blue"));
        Assert.Equal(new[] { "blue", "white" }, Words("Blue/White"));
        Assert.Equal(new[] { "white", "green" }, Words("white_green_combo"));
        Assert.Equal(new[] { "white" }, Words("Ke'oke'o (White)"));
        Assert.True(MarkerPaint.Of("Silver").Single().Metal);
        Assert.False(MarkerPaint.Of("Red").Single().Metal);
        Assert.Empty(Words("Championship"));
        Assert.Empty(Words("Member"));
        Assert.Empty(Words("Golden Bear"));
        Assert.Empty(Words(null));
    }

    [Fact]
    public void The_name_comes_first_then_the_cards_color_and_otherwise_none()
    {
        var none = new Dictionary<int, int>();
        Assert.Equal("black", new FittedTee("blue", "Black", null, null, null, none).MarkerColors.Single().Word);
        Assert.Equal("gold", new FittedTee("gold", "Championship", null, null, null, none).MarkerColors.Single().Word);
        Assert.Empty(new FittedTee("member", "Member", null, null, null, none).MarkerColors);
    }
}
