using System.Text.Json;
using GrimesGolf.Core;
using GrimesGolf.Core.Course;
using Xunit;
using Xunit.Abstractions;

namespace GrimesGolf.Tests;

/// <summary>
/// The landmark files kept in the project (<c>tools/landmarks/&lt;course id&gt;.json</c>) for the famous courses: each one
/// reads, names only props and species the game has, and puts nothing on the play of its course (a tee, fairway,
/// green, bunker or water) where that course's folder is on this PC (<c>courses/</c>, not in git; skipped where it isn't).
/// </summary>
public class LandmarkFilesTests(ITestOutputHelper output)
{
    // Any frame will do for reading: the files are in latitude and longitude.
    private static readonly GeoFrame Anywhere = new(33, -82, 110900, 92800);

    private static string Repo()
    {
        string? dir = AppContext.BaseDirectory;
        while (dir != null && !Directory.Exists(Path.Combine(dir, "tools", "landmarks"))) dir = Path.GetDirectoryName(dir);
        Assert.NotNull(dir);
        return dir!;
    }

    private static string[] Files() => Directory.GetFiles(Path.Combine(Repo(), "tools", "landmarks"), "*.json");

    /// <summary>
    /// The folder of downloaded courses: the checkout's <c>courses</c>, or (from a worktree inside the checkout) the
    /// nearest one above it. Null when there's none on this PC.
    /// </summary>
    private static string? Courses()
    {
        for (string? dir = Repo(); dir != null; dir = Path.GetDirectoryName(dir))
        {
            string courses = Path.Combine(dir, "courses");
            if (Directory.Exists(courses) && Directory.EnumerateDirectories(courses).Any(d => File.Exists(Path.Combine(d, CoursePack.ManifestFile))))
                return courses;
        }
        return null;
    }

    private static HashSet<string> Species() =>
        Directory.GetFiles(Path.Combine(Repo(), "tools", "trees", "species"), "*.json", SearchOption.AllDirectories)
            .Select(f => Path.GetFileNameWithoutExtension(f)).ToHashSet();

    [Fact]
    public void Every_landmarks_file_reads_with_props_and_species_the_game_has()
    {
        var species = Species();
        var files = Files();
        Assert.NotEmpty(files);
        foreach (var file in files)
        {
            string name = Path.GetFileName(file);
            string json = File.ReadAllText(file);
            using (var doc = JsonDocument.Parse(json)) Assert.Equal(JsonValueKind.Object, doc.RootElement.ValueKind);
            Assert.True(CoursePack.ValidId(Path.GetFileNameWithoutExtension(file)), name);
            var marks = CourseLandmarks.Parse(json, Anywhere);
            Assert.False(marks.IsEmpty, name);
            // Everything written was read: nothing is dropped for a missing field or a misspelling.
            using (var doc = JsonDocument.Parse(json))
            {
                int Count(string key) => doc.RootElement.TryGetProperty(key, out var list) ? list.GetArrayLength() : 0;
                Assert.True(Count("trees") == marks.Trees.Count, $"{name}: a tree can't be read");
                Assert.True(Count("areas") == marks.Areas.Count, $"{name}: an area can't be read");
                Assert.True(Count("clear") == marks.Clear.Count, $"{name}: a clear ring can't be read");
                Assert.True(Count("props") == marks.Props.Count, $"{name}: a prop can't be read");
            }
            foreach (var p in marks.Props) Assert.True(LandmarkProps.KindOf(p.Kind) != null, $"{name}: no prop '{p.Kind}'");
            foreach (var t in marks.Trees) Assert.True(species.Contains(t.Species), $"{name}: no species '{t.Species}'");
            foreach (var a in marks.Areas.Where(a => a.Kind == LandmarkAreaKind.Stand))
                Assert.True(species.Contains(a.Species!), $"{name}: no species '{a.Species}'");
        }
    }

    [Fact]
    public void A_prop_s_style_is_read_written_and_placed()
    {
        const string json = """
            { "props": [{ "kind": "lighthouse", "at": [33.001, -82.0], "style": "White" },
                        { "kind": "lighthouse", "at": [33.002, -82.0] }] }
            """;
        var marks = CourseLandmarks.Parse(json, Anywhere);
        Assert.Equal(new[] { "white", null }, marks.Props.Select(p => p.Style));
        var placed = LandmarkProps.Place(marks.Props);
        Assert.Equal(new[] { true, false }, placed.Select(p => p.White));
        // Written back as it was read; a prop with none writes none.
        var again = CourseLandmarks.Parse(marks.ToJson(Anywhere), Anywhere);
        Assert.Equal(new[] { "white", null }, again.Props.Select(p => p.Style));
        Assert.DoesNotContain("style", CourseLandmarks.Parse("""{ "props": [{ "kind": "tent", "at": [33.0, -82.0] }] }""", Anywhere).ToJson(Anywhere));
    }

    [Fact]
    public void A_lighthouse_s_height_is_read_written_built_and_in_the_fingerprint()
    {
        const string json = """
            { "props": [{ "kind": "lighthouse", "at": [33.001, -82.0], "height": 27.4 },
                        { "kind": "lighthouse", "at": [33.002, -82.0] },
                        { "kind": "tent", "at": [33.003, -82.0], "height": 27.4 }] }
            """;
        var marks = CourseLandmarks.Parse(json, Anywhere);
        Assert.Equal(new double?[] { 27.4, null, 27.4 }, marks.Props.Select(p => p.Height));
        Assert.Equal(new double?[] { 27.4, null, 27.4 }, CourseLandmarks.Parse(marks.ToJson(Anywhere), Anywhere).Props.Select(p => p.Height));

        // Only a lighthouse is built to a height: the rest of the library is one size.
        var placed = LandmarkProps.Place(marks.Props);
        Assert.Equal(new double?[] { 27.4, null, null }, placed.Select(p => p.Height));
        Assert.Equal(27.4, PropShapes.LighthouseTower(placed[0]) + PropShapes.LanternHeight + PropShapes.LanternRoof, 6);
        Assert.Equal(PropShapes.LighthouseHeight, PropShapes.LighthouseTower(placed[1]));

        // A ball 23 up meets the tall one, and passes over the usual one.
        var field = new PropField(placed, null);
        var far = placed[0].At + new P2(0, 100);
        Assert.True(field.Meets(placed[0].At + new P2(1, 0), 23, far, out _));
        Assert.False(field.Meets(placed[1].At + new P2(1, 0), 23, far, out _));

        // So its height is hashed; props without one leave a course the fingerprint it had.
        string plain = CourseFingerprint.Of([], null);
        Assert.Equal(plain, CourseFingerprint.Of([], null, props: [placed[1], placed[2]]));
        Assert.NotEqual(plain, CourseFingerprint.Of([], null, props: [placed[0]]));
    }

    /// <summary>Whether a point is on what's played: a tee, fairway, green (with its fringe), bunker or water.</summary>
    private static string? OnPlay(Course course, P2 p)
    {
        var h = course.Holes[0];
        if (h.Water.Any(w => w.Contains(p))) return "water";
        if (h.Bunkers.Any(b => b.Contains(p))) return "a bunker";
        if (h.Greens.Any(g => g.Contains(p) || g.IsNear(p, Hole.FringeWidth))) return "a green";
        if (h.Tees.Any(t => t.Contains(p)) || course.Holes.Any(o => o.Tee.DistanceTo(p) <= Hole.TeeBoxRadius)) return "a tee";
        if (h.Fairways.Any(f => f.Contains(p))) return "a fairway";
        return null;
    }

    [Fact]
    public void Nothing_in_a_landmarks_file_sits_on_the_play_of_its_course()
    {
        string? courses = Courses();
        if (courses == null) { output.WriteLine("No courses on this PC: skipped."); return; }
        var wrong = new List<string>();
        int checkedCourses = 0;
        foreach (var file in Files())
        {
            string id = Path.GetFileNameWithoutExtension(file);
            string folder = Path.Combine(courses, id);
            if (!File.Exists(Path.Combine(folder, CoursePack.ManifestFile))) { output.WriteLine($"{id}: not on this PC, skipped."); continue; }
            var course = CoursePack.Read(folder).Load(ground: false, trees: false, shapeWater: false);
            if (course.Frame is not { } frame || course.Holes.Count == 0) continue;
            checkedCourses++;
            var marks = CourseLandmarks.Parse(File.ReadAllText(file), frame);
            void Check(string what, P2 p)
            {
                if (OnPlay(course, p) is { } on) wrong.Add($"{id}: {what} at {frame.Lat(p):0.000000}, {frame.Lon(p):0.000000} is on {on}");
            }
            foreach (var t in marks.Trees) Check($"the {t.Species}", t.At);
            foreach (var p in LandmarkProps.Place(marks.Props))
            {
                var (hf, hr) = PropShapes.Footprint(p);
                foreach (var (f, r) in new[] { (0.0, 0.0), (hf, hr), (hf, -hr), (-hf, hr), (-hf, -hr), (hf, 0), (-hf, 0), (0, hr), (0, -hr) })
                    Check($"the {p.Kind}", p.Point(f, r));
            }
            // Areas plant only off the play themselves; one mostly on it is in the wrong place.
            foreach (var a in marks.Areas)
            {
                var box = a.Ring.Box;
                int inside = 0, onPlay = 0;
                for (double x = box.Min.X; x <= box.Max.X; x += 2)
                    for (double z = box.Min.Z; z <= box.Max.Z; z += 2)
                    {
                        var p = new P2(x, z);
                        if (!a.Ring.Contains(p)) continue;
                        inside++;
                        if (OnPlay(course, p) != null) onPlay++;
                    }
                if (inside > 0 && onPlay > inside / 2)
                    wrong.Add($"{id}: the {a.Kind} area round {frame.Lat(a.Ring.Centroid):0.000000}, {frame.Lon(a.Ring.Centroid):0.000000} is mostly on the play ({onPlay} of {inside})");
            }
        }
        output.WriteLine($"{checkedCourses} courses checked.");
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }
}
