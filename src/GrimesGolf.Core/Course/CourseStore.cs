using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GrimesGolf.Core.Course;

/// <summary>A course that can be downloaded, as the catalog lists it.</summary>
/// <param name="File">The zip's name, beside the catalog.</param>
public sealed record CatalogCourse(
    string Id, string Name, string? Place, string Description, int Version, string File, long Bytes, string Sha256, int Holes, int Par, int Yards)
{
    /// <summary>The name it will have on the course list.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string Title => Place == null ? Name : $"{Name} ({Place})";
}

/// <summary>
/// The list of what can be downloaded: <c>catalog.json</c>, published beside the courses' zips
/// (<c>tools/publish-courses.ps1</c>) and the scenery packs (<c>tools/publish-scenery.ps1</c>, see <see cref="SceneryStore"/>).
/// </summary>
public static partial class CourseCatalog
{
    public const string FileName = "catalog.json";
    /// <summary>
    /// A catalog with a higher format number needs a newer app. (Listing scenery packs didn't raise it: an app from
    /// before them reads the courses and passes over the rest, so it keeps its Get More Courses.)
    /// </summary>
    public const int Format = 1;
    /// <summary>Nothing bigger is downloaded (Deer Run's zip is about 7 MB, the trees' scenery pack about 100).</summary>
    public const long MaxBytes = 300_000_000;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        TypeInfoResolver = Storage.CoreJsonContext.Resolver,
    };

    internal sealed record Document(int Format, CatalogCourse[]? Courses, CatalogScenery[]? Scenery = null);

    /// <param name="scenery">The scenery packs on the list (publishing courses keeps the ones already there, and the other way round).</param>
    public static string ToJson(IEnumerable<CatalogCourse> courses, IEnumerable<CatalogScenery>? scenery = null) => JsonSerializer.Serialize(
        new Document(Format, courses.OrderBy(c => c.Title, StringComparer.OrdinalIgnoreCase).ToArray(),
            (scenery ?? []).OrderBy(s => s.Id, StringComparer.Ordinal).ThenBy(s => s.Platform, StringComparer.Ordinal).ToArray()), Json);

    /// <summary>
    /// The list to publish, given what's on it now and the courses just built: nothing leaves the list unless it's asked
    /// to, so a course missing from this PC stays up. A course built at the same version as the live one keeps the live
    /// one (players have that zip, and its hash, already): to change a course, raise its version.
    /// </summary>
    /// <param name="remove">Ids to take off the list.</param>
    /// <returns>The new list, and which of the built courses need uploading.</returns>
    public static (IReadOnlyList<CatalogCourse> Courses, IReadOnlyList<CatalogCourse> Upload) Merge(
        IEnumerable<CatalogCourse> live, IEnumerable<CatalogCourse> built, IEnumerable<string> remove)
    {
        var gone = remove.ToHashSet();
        var courses = live.Where(c => !gone.Contains(c.Id)).ToDictionary(c => c.Id);
        var upload = new List<CatalogCourse>();
        foreach (var course in built.Where(c => !gone.Contains(c.Id)))
        {
            if (courses.TryGetValue(course.Id, out var current) && current.Version >= course.Version) continue;
            courses[course.Id] = course;
            upload.Add(course);
        }
        return (courses.Values.OrderBy(c => c.Title, StringComparer.OrdinalIgnoreCase).ToList(), upload);
    }

    /// <summary>
    /// The list of scenery packs to publish, given what's on it now and the packs just built. As <see cref="Merge"/>: a
    /// pack (for a platform) is replaced only by a higher version, and nothing else leaves the list.
    /// </summary>
    public static (IReadOnlyList<CatalogScenery> Scenery, IReadOnlyList<CatalogScenery> Upload) MergeScenery(
        IEnumerable<CatalogScenery> live, IEnumerable<CatalogScenery> built)
    {
        var packs = live.ToDictionary(s => (s.Id, s.Platform));
        var upload = new List<CatalogScenery>();
        foreach (var pack in built)
        {
            if (packs.TryGetValue((pack.Id, pack.Platform), out var current) && current.Version >= pack.Version) continue;
            packs[(pack.Id, pack.Platform)] = pack;
            upload.Add(pack);
        }
        return (packs.Values.OrderBy(s => s.Id, StringComparer.Ordinal).ThenBy(s => s.Platform, StringComparer.Ordinal).ToList(), upload);
    }

    /// <summary>The usable courses in a catalog (the catalog comes off the internet: anything malformed is left out).</summary>
    public static IReadOnlyList<CatalogCourse> Parse(ReadOnlySpan<byte> json) =>
        (Read(json).Courses ?? Array.Empty<CatalogCourse>()).Where(Usable).ToList();

    /// <summary>The usable scenery packs in a catalog (none in one from before there were any).</summary>
    public static IReadOnlyList<CatalogScenery> ParseScenery(ReadOnlySpan<byte> json) =>
        (Read(json).Scenery ?? Array.Empty<CatalogScenery>()).Where(Usable).ToList();

    private static Document Read(ReadOnlySpan<byte> json)
    {
        Document? doc;
        try { doc = JsonSerializer.Deserialize<Document>(json, Json); }
        catch (JsonException ex) { throw new InvalidDataException($"The course list can't be read: {ex.Message}"); }
        if (doc == null) throw new InvalidDataException("The course list is empty.");
        if (doc.Format > Format) throw new InvalidDataException("The course list needs a newer version of the app.");
        return doc;
    }

    private static bool Usable(CatalogScenery? s) =>
        s != null && CoursePack.ValidId(s.Id) && s.Version > 0 && s.Platform != null && PlatformName().IsMatch(s.Platform) &&
        s.File != null && PackName().IsMatch(s.File) && s.Bytes > 0 && s.Bytes <= MaxBytes && s.Sha256 != null && Hash().IsMatch(s.Sha256);

    private static bool Usable(CatalogCourse? c) =>
        c != null && CoursePack.ValidId(c.Id) && !string.IsNullOrWhiteSpace(c.Name) && c.Version > 0 && c.File != null && ZipName().IsMatch(c.File) &&
        c.Bytes > 0 && c.Bytes <= MaxBytes && c.Sha256 != null && Hash().IsMatch(c.Sha256);

    [GeneratedRegex("^[a-z0-9][a-z0-9.-]*\\.zip$")]
    private static partial Regex ZipName();

    [GeneratedRegex("^[a-z0-9][a-z0-9.-]*\\.pck$")]
    private static partial Regex PackName();

    [GeneratedRegex("^[a-z0-9]+$")]
    internal static partial Regex PlatformName();

    [GeneratedRegex("^[0-9a-f]{64}$")]
    private static partial Regex Hash();
}

/// <summary>Downloading a file that was listed (by the catalog, or in the code), checked against the size and hash listed for it.</summary>
internal static class CatalogDownload
{
    /// <summary>Throws <see cref="InvalidDataException"/> if what arrives isn't what was listed.</summary>
    /// <param name="progress">How far through the download, 0 to 1.</param>
    public static async Task Fetch(HttpClient http, string url, string path, long bytes, string sha256, Action<double>? progress, CancellationToken cancel)
    {
        using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancel);
        response.EnsureSuccessStatusCode();
        await using var source = await response.Content.ReadAsStreamAsync(cancel);
        await using var target = File.Create(path);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[1 << 16];
        long total = 0;
        while (await source.ReadAsync(buffer, cancel) is var n and > 0)
        {
            total += n;
            if (total > bytes) throw new InvalidDataException("The download is bigger than it should be.");
            hash.AppendData(buffer, 0, n);
            await target.WriteAsync(buffer.AsMemory(0, n), cancel);
            progress?.Invoke((double)total / bytes);
        }
        if (total != bytes || Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant() != sha256)
            throw new InvalidDataException("The download isn't the file expected (it may have been cut short). Try again.");
    }
}

/// <summary>
/// Downloading courses into a folder (a folder per course, which <see cref="CourseLibrary.Scan"/> then finds). A download
/// is checked against the catalog's hash, unpacked beside the real folder, built once to prove it loads, and only then
/// swapped in, so a failure at any point leaves the course as it was.
/// </summary>
public sealed class CourseStore(HttpClient http, string catalogUrl, string folder)
{
    /// <summary>
    /// What an unpacked course may hold. Anything else in a zip (or anything in a subfolder) is passed over, never
    /// written, so a zip made for a newer app installs here without the files it doesn't know. (Apps from before this
    /// refused such a zip outright: see "Course zips and older versions of the app" in docs/development.md.)
    /// </summary>
    private static readonly string[] PackFiles = { CoursePack.ManifestFile, CoursePack.MapFile, CoursePack.GroundFile, CoursePack.TreesFile, CoursePack.HorizonFile, CoursePack.HorizonCoverFile };
    private const long MaxUnpackedBytes = 2 * CourseCatalog.MaxBytes;

    /// <summary>The course list from the catalog. Throws if it can't be fetched or read.</summary>
    public async Task<IReadOnlyList<CatalogCourse>> FetchCatalog(CancellationToken cancel = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        return CourseCatalog.Parse(await http.GetByteArrayAsync(catalogUrl + CourseCatalog.FileName, timeout.Token));
    }

    /// <summary>Downloads a course and installs it, replacing any older copy here.</summary>
    /// <param name="progress">How far through the download, 0 to 1.</param>
    public async Task Install(CatalogCourse course, Action<double>? progress = null, CancellationToken cancel = default)
    {
        Directory.CreateDirectory(folder);
        string zip = Path.Combine(folder, $".download-{course.Id}.zip");
        try
        {
            await Download(course, zip, progress, cancel);
            await Task.Run(() => Unpack(zip, course), cancel);
        }
        finally
        {
            File.Delete(zip);
        }
    }

    private Task Download(CatalogCourse course, string path, Action<double>? progress, CancellationToken cancel) =>
        CatalogDownload.Fetch(http, catalogUrl + course.File, path, course.Bytes, course.Sha256, progress, cancel);

    /// <summary>Unpacks a checked zip and swaps it in.</summary>
    internal void Unpack(string zip, CatalogCourse course)
    {
        string fresh = Path.Combine(folder, $".new-{course.Id}"), old = Path.Combine(folder, $".old-{course.Id}"), target = Path.Combine(folder, course.Id);
        DeleteFolder(fresh);
        try
        {
            Directory.CreateDirectory(fresh);
            Extract(zip, fresh);
            var pack = CoursePack.Read(fresh);
            if (pack.Id != course.Id || pack.Version != course.Version)
                throw new InvalidDataException($"The download holds {pack.Id} version {pack.Version}, not {course.Id} version {course.Version}.");
            try { pack.Load(); }
            catch (Exception ex) { throw new InvalidDataException($"The downloaded course doesn't load: {ex.Message}"); }

            DeleteFolder(old);
            if (Directory.Exists(target)) Directory.Move(target, old);
            try { Directory.Move(fresh, target); }
            catch
            {
                if (Directory.Exists(old)) Directory.Move(old, target);
                throw;
            }
            DeleteFolder(old);
        }
        finally
        {
            DeleteFolder(fresh);
        }
    }

    private static void Extract(string zip, string into)
    {
        using var archive = ZipFile.OpenRead(zip);
        long total = 0;
        foreach (var entry in archive.Entries)
        {
            // Only the known names are written, so nothing can land outside the folder; the rest are for a newer app.
            if (!PackFiles.Contains(entry.FullName)) continue;
            total += entry.Length;
            if (total > MaxUnpackedBytes) throw new InvalidDataException("The download unpacks to too much.");
            entry.ExtractToFile(Path.Combine(into, entry.FullName));
        }
    }

    /// <summary>Removes a downloaded course (one that came with the app is in another folder, and stays).</summary>
    public void Remove(string id)
    {
        if (CoursePack.ValidId(id)) DeleteFolder(Path.Combine(folder, id));
    }

    public bool Has(string id) => CoursePack.ValidId(id) && Directory.Exists(Path.Combine(folder, id));

    /// <summary>
    /// Zips a course folder for publishing: its entry in the catalog, with the zip beside it in <paramref name="outFolder"/>.
    /// Only the files every version of the app takes go in. A scorecard beside the course that the game would show
    /// (<see cref="ShownCard"/>) goes into the zip's <c>course.json</c> (<see cref="CoursePack.CardKey"/>), which every
    /// version reads by the keys it knows, rather than as a file of its own, which older versions would refuse; so does
    /// its <c>buildings.json</c> (<see cref="CoursePack.BuildingsKey"/>).
    /// </summary>
    public static CatalogCourse Publish(CoursePack pack, Course course, string outFolder)
    {
        Directory.CreateDirectory(outFolder);
        string name = $"{pack.Id}-{pack.Version}.zip", path = Path.Combine(outFolder, name);
        File.Delete(path);
        using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
            foreach (var file in PackFiles.Where(f => File.Exists(Path.Combine(pack.Folder, f))))
            {
                string from = Path.Combine(pack.Folder, file);
                if (file == CoursePack.ManifestFile && ManifestForZip(pack, course) is { } manifest)
                {
                    var entry = archive.CreateEntry(file, CompressionLevel.Optimal);
                    entry.LastWriteTime = File.GetLastWriteTime(from);
                    using var s = entry.Open();
                    s.Write(System.Text.Encoding.UTF8.GetBytes(manifest));
                }
                else archive.CreateEntryFromFile(from, file, CompressionLevel.Optimal);
            }
        byte[] bytes = File.ReadAllBytes(path);
        return new CatalogCourse(pack.Id, pack.ShownName, pack.Place, pack.Description, pack.Version, name, bytes.Length,
            Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(), course.Holes.Count, course.Holes.Sum(h => h.Par), (int)Math.Round(course.Holes.Sum(h => h.LengthYards)));
    }

    /// <summary>
    /// The course's <c>course.json</c> with its scorecard in it, when <c>scorecard.json</c> beside it is one the game
    /// would show for the course (matched surely, looking like the course); null to zip the manifest as it is.
    /// </summary>
    internal static string? ManifestWithCard(CoursePack pack, Course course)
    {
        if (!File.Exists(Path.Combine(pack.Folder, Scorecard.FileName)) || pack.LoadScorecard() is not { } card) return null;
        if (ShownCard.For(card, course) == null) return null;
        var json = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(pack.Folder, CoursePack.ManifestFile)))!.AsObject();
        json[CoursePack.CardKey] = System.Text.Json.Nodes.JsonNode.Parse(card.ToJson());
        return json.ToJsonString(ZipManifestJson);
    }

    /// <summary>
    /// The course's <c>course.json</c> as it goes in its zip: with its scorecard in (<see cref="ManifestWithCard"/>) and
    /// its <c>buildings.json</c> under <see cref="CoursePack.BuildingsKey"/>, where it has a file that can be read (the
    /// same reason: a file of its own would make older versions refuse the zip); null to zip the manifest as it is.
    /// </summary>
    internal static string? ManifestForZip(CoursePack pack, Course course)
    {
        string? withCard = ManifestWithCard(pack, course);
        string buildingsFile = Path.Combine(pack.Folder, BuildingSurvey.FileName);
        if (!File.Exists(buildingsFile)) return withCard;
        string text = File.ReadAllText(buildingsFile);
        try { BuildingSurvey.Parse(text); }
        catch (InvalidDataException) { return withCard; }
        var json = System.Text.Json.Nodes.JsonNode.Parse(withCard ?? File.ReadAllText(Path.Combine(pack.Folder, CoursePack.ManifestFile)))!.AsObject();
        json[CoursePack.BuildingsKey] = System.Text.Json.Nodes.JsonNode.Parse(text);
        return json.ToJsonString(ZipManifestJson);
    }

    private static readonly JsonSerializerOptions ZipManifestJson = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static void DeleteFolder(string path)
    {
        if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
    }
}
