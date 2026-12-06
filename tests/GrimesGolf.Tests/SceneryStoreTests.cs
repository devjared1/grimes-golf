using System.Net;
using System.Security.Cryptography;
using System.Text;
using GrimesGolf.Core.Course;
using Xunit;

namespace GrimesGolf.Tests;

public sealed class SceneryStoreTests : IDisposable
{
    private const string Catalog = "https://courses.test/";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "grimes-scenery-" + Guid.NewGuid().ToString("N"));
    /// <summary>What the server answers for a file: each request takes the next body (the last one from then on).</summary>
    private readonly Dictionary<string, Queue<byte[]>> _served = new();
    private int _requests;

    public SceneryStoreTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private sealed class Server(SceneryStoreTests test) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            test._requests++;
            if (!test._served.TryGetValue(request.RequestUri!.AbsolutePath.TrimStart('/'), out var bodies))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            byte[] body = bodies.Count > 1 ? bodies.Dequeue() : bodies.Peek();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) });
        }
    }

    private string Folder => Path.Combine(_root, "scenery");

    private SceneryStore NewStore(string platform = SceneryStore.Desktop) => new(new HttpClient(new Server(this)), Catalog, Folder, platform);

    private static CatalogScenery Listed(string id, int version, string platform = SceneryStore.Desktop, string hash = "a") =>
        new(id, version, platform, SceneryStore.FileName(id, version, platform), 1, new string(hash[0], 64));

    /// <summary>A catalog entry for a pack with this body; the server answers with <paramref name="answers"/> in turn (the body itself if none).</summary>
    private CatalogScenery Serve(string id, int version, byte[] body, params byte[][] answers)
    {
        string file = SceneryStore.FileName(id, version, SceneryStore.Desktop);
        _served[file] = new Queue<byte[]>(answers.Length > 0 ? answers : new[] { body });
        return new CatalogScenery(id, version, SceneryStore.Desktop, file, body.Length, Convert.ToHexString(SHA256.HashData(body)).ToLowerInvariant());
    }

    private static byte[] Body(string text) => Encoding.UTF8.GetBytes(text);

    private void Keep(string name)
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(Path.Combine(Folder, name), "pack");
    }

    [Fact]
    public void ANeedIsAnIdAndAVersion()
    {
        Assert.Equal(new SceneryNeed("trees-southeast", 3), SceneryNeed.Parse("trees-southeast@3"));
        Assert.Equal("turf@2", new SceneryNeed("turf", 2).ToString());
        foreach (var bad in new[] { null, "", "trees", "trees@", "trees@0", "trees@-1", "trees@x", "Trees@1", "../trees@1", "trees@1@2", "trees @1" })
            Assert.Null(SceneryNeed.Parse(bad));
    }

    [Fact]
    public void ACourseListsItsSceneryAndLoadsWithoutIt()
    {
        var deerRun = CourseLibrary.All.Single(e => e.Pack.Id == "deer-run").Pack;
        Assert.Equal(new[] { new SceneryNeed("trees-southeast", 1) }, deerRun.Scenery);

        string folder = Path.Combine(_root, "course");
        Directory.CreateDirectory(folder);
        File.Copy(Path.Combine(deerRun.Folder, CoursePack.MapFile), Path.Combine(folder, CoursePack.MapFile));
        string Manifest(string scenery) => $$"""{"id":"test-course","name":"Deer Run","version":1{{scenery}}}""";

        File.WriteAllText(Path.Combine(folder, CoursePack.ManifestFile), Manifest(""));
        Assert.Empty(CoursePack.Read(folder).Scenery);

        // What can't be read is left out: scenery never stops a course loading.
        File.WriteAllText(Path.Combine(folder, CoursePack.ManifestFile), Manifest(""","scenery":["turf@2","nonsense",7,"trees-southeast@3"]"""));
        Assert.Equal(new[] { new SceneryNeed("turf", 2), new SceneryNeed("trees-southeast", 3) }, CoursePack.Read(folder).Scenery);
        File.WriteAllText(Path.Combine(folder, CoursePack.ManifestFile), Manifest(""","scenery":"trees-southeast@3" """));
        Assert.Empty(CoursePack.Read(folder).Scenery);

        // (Two readings of the same folder are the same course: the course list keeps what it has loaded by that.)
        Assert.Equal(CoursePack.Read(folder), CoursePack.Read(folder));
    }

    [Fact]
    public void TheCatalogListsSceneryBesideTheCourses()
    {
        var courses = new[] { new CatalogCourse("deer-run", "Deer Run", null, "", 2, "deer-run-2.zip", 7, new string('c', 64), 18, 72, 6500) };
        var scenery = new[] { Listed("turf", 2), Listed("trees-southeast", 3, "ios"), Listed("trees-southeast", 3) };
        byte[] json = Encoding.UTF8.GetBytes(CourseCatalog.ToJson(courses, scenery));

        Assert.Equal(courses, CourseCatalog.Parse(json));
        Assert.Equal(new[] { scenery[2], scenery[1], scenery[0] }, CourseCatalog.ParseScenery(json));
        Assert.Contains($"\"format\": {CourseCatalog.Format}", Encoding.UTF8.GetString(json));
    }

    [Fact]
    public void ACatalogFromBeforeSceneryHasNone()
    {
        byte[] json = Body("""{"format":1,"courses":[]}""");
        Assert.Empty(CourseCatalog.ParseScenery(json));
        Assert.Empty(CourseCatalog.Parse(json));
    }

    [Fact]
    public void ListingSceneryKeepsTheFormatAppsFromBeforeItRead()
    {
        // An app from before scenery packs refuses any format above 1, and passes over what it doesn't know in format 1.
        Assert.Equal(1, CourseCatalog.Format);
        Assert.Contains("\"format\": 1", CourseCatalog.ToJson(Array.Empty<CatalogCourse>(), new[] { Listed("trees", 1) }));
    }

    [Fact]
    public void MalformedSceneryIsLeftOutOfTheCatalog()
    {
        string hash = new('a', 64);
        string Entry(string id = "trees", int version = 1, string platform = "desktop", string file = "trees-1.desktop.pck", long bytes = 5, string? sha = null) =>
            $$"""{"id":"{{id}}","version":{{version}},"platform":"{{platform}}","file":"{{file}}","bytes":{{bytes}},"sha256":"{{sha ?? hash}}"}""";
        string[] bad =
        {
            Entry(id: "Trees"), Entry(id: "../trees"), Entry(version: 0), Entry(platform: "Desk top"), Entry(platform: ""),
            Entry(file: "../trees.pck"), Entry(file: "sub/trees.pck"), Entry(file: "trees.zip"), Entry(file: "http://elsewhere/trees.pck"),
            Entry(bytes: 0), Entry(bytes: CourseCatalog.MaxBytes + 1), Entry(sha: "abc"), """{"id":"trees"}""", "null",
        };
        byte[] json = Body($$"""{"format":1,"courses":[],"scenery":[{{string.Join(",", bad)}},{{Entry()}}]}""");
        Assert.Equal(new[] { new CatalogScenery("trees", 1, "desktop", "trees-1.desktop.pck", 5, hash) }, CourseCatalog.ParseScenery(json));
    }

    [Fact]
    public void ACatalogInANewerFormatIsRefused()
    {
        byte[] json = Body($$"""{"format":{{CourseCatalog.Format + 1}},"courses":[],"scenery":[]}""");
        Assert.Throws<InvalidDataException>(() => CourseCatalog.ParseScenery(json));
    }

    [Fact]
    public void PublishingSceneryOnlyReplacesAPackWithAHigherVersion()
    {
        var live = new[] { Listed("same", 2), Listed("older", 2), Listed("newer", 2), Listed("newer", 2, "ios"), Listed("elsewhere", 1) };
        var built = new[] { Listed("same", 2, hash: "b"), Listed("older", 1, hash: "b"), Listed("newer", 3, hash: "b"), Listed("fresh", 1, hash: "b") };
        var (scenery, upload) = CourseCatalog.MergeScenery(live, built);

        Assert.Equal(new[] { built[2], built[3] }, upload);
        Assert.Equal(new[] { live[4], built[3], built[2], live[3], live[1], live[0] }, scenery);   // by id, then platform
    }

    [Fact]
    public void WhatACourseNeedsIsDownloadedOnceAndAgainOnlyForAHigherVersion()
    {
        var needs = new[] { new SceneryNeed("trees", 2), new SceneryNeed("turf", 1), new SceneryNeed("props", 1), new SceneryNeed("rocks", 5), new SceneryNeed("trees", 1) };
        var catalog = new[]
        {
            Listed("trees", 3), Listed("trees", 9, "ios"),   // (another platform's pack is never this one's)
            Listed("turf", 2),
            Listed("rocks", 4),                               // older than the course asks for: not worth having
            Listed("unused", 1),
        };
        IReadOnlyList<string> Wanted(params (string Id, int Version)[] installed) =>
            SceneryStore.Wanted(needs, catalog, SceneryStore.Desktop, installed.ToDictionary(i => i.Id, i => i.Version)).Select(s => $"{s.Id}@{s.Version}").ToList();

        Assert.Equal(new[] { "trees@3", "turf@2" }, Wanted());
        Assert.Equal(new[] { "trees@3" }, Wanted(("trees", 2), ("turf", 2)));
        Assert.Empty(Wanted(("trees", 3), ("turf", 7)));
        Assert.Empty(SceneryStore.Wanted(Array.Empty<SceneryNeed>(), catalog, SceneryStore.Desktop, new Dictionary<string, int>()));
        Assert.Empty(SceneryStore.Wanted(needs, catalog, "console", new Dictionary<string, int>()));
    }

    [Fact]
    public async Task ADownloadedPackIsKeptUnderItsVersion()
    {
        byte[] body = Body("a pack of trees");
        var pack = Serve("trees-southeast", 1, body);
        var store = NewStore();
        var progress = new List<double>();

        string path = await store.Install(pack, progress.Add);

        Assert.Equal(Path.Combine(Folder, "trees-southeast-1.desktop.pck"), path);
        Assert.Equal(body, File.ReadAllBytes(path));
        Assert.Equal(1.0, progress[^1]);
        Assert.Equal((path, 1), store.Installed()["trees-southeast"]);
        Assert.Empty(store.Wanted(new[] { new SceneryNeed("trees-southeast", 1) }, new[] { pack }));
        Assert.Equal(new[] { path }, Directory.GetFiles(Folder));
    }

    [Fact]
    public async Task ADamagedDownloadIsRejectedAndTriedAgain()
    {
        byte[] body = Body("a pack of trees");
        var pack = Serve("trees", 1, body, Body("a pack of trExs"), body);

        string path = await NewStore().Install(pack);

        Assert.Equal(2, _requests);
        Assert.Equal(body, File.ReadAllBytes(path));
    }

    [Fact]
    public async Task ADownloadThatStaysDamagedLeavesNothingBehind()
    {
        Keep("trees-1.desktop.pck");
        byte[] body = Body("a newer pack of trees");
        foreach (var wrong in new[] { Body("a newer pack of trExs"), Body("cut sho"), Body("a newer pack of trees and then some") })
        {
            _requests = 0;
            var pack = Serve("trees", 2, body, wrong);
            var store = NewStore();

            await Assert.ThrowsAsync<InvalidDataException>(() => store.Install(pack));

            Assert.Equal(2, _requests);
            Assert.Equal(new[] { "trees-1.desktop.pck" }, Directory.GetFiles(Folder).Select(Path.GetFileName));
            Assert.Equal(1, store.Installed()["trees"].Version);
        }
    }

    [Fact]
    public async Task APackThatIsntOnTheServerLeavesNothingBehind()
    {
        var store = NewStore();
        await Assert.ThrowsAsync<HttpRequestException>(() => store.Install(Listed("missing", 1)));
        Assert.Empty(Directory.GetFiles(Folder));
        await Assert.ThrowsAsync<InvalidDataException>(() => store.Install(Listed("trees", 1, "ios")));
    }

    [Fact]
    public void TheNewestOfEachPackIsTheOneKeptAndTheRestGoWhenTidying()
    {
        foreach (var name in new[]
                 {
                     "trees-southeast-2.desktop.pck", "trees-southeast-10.desktop.pck", "trees-southeast-9.desktop.pck",
                     "turf-1.desktop.pck", "turf-4.ios.pck", ".download-turf.desktop.pck", "notes.txt", "Odd Name.pck",
                 })
            Keep(name);
        var store = NewStore();

        Assert.Equal(new[] { ("trees-southeast", 10), ("turf", 1) }, store.Installed().OrderBy(p => p.Key).Select(p => (p.Key, p.Value.Version)));
        Assert.Equal(4, NewStore("ios").Installed()["turf"].Version);

        store.Prune();

        // (Another platform's pack, and files that aren't packs, are none of this store's business.)
        Assert.Equal(new[] { "Odd Name.pck", "notes.txt", "trees-southeast-10.desktop.pck", "turf-1.desktop.pck", "turf-4.ios.pck" },
            Directory.GetFiles(Folder).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal));
    }

    [Fact]
    public void APackTheGameCantLoadIsThrownAway()
    {
        Keep("trees-1.desktop.pck");
        string outside = Path.Combine(_root, "elsewhere.pck");
        File.WriteAllText(outside, "not ours");
        var store = NewStore();

        store.Discard(outside);
        store.Discard(Path.Combine(Folder, "trees-1.desktop.pck"));

        Assert.True(File.Exists(outside));
        Assert.Empty(store.Installed());
    }

    [Fact]
    public async Task ABuiltPackIsPublishedUnderItsNameAndDownloadsAsListed()
    {
        string built = Path.Combine(_root, "built.pck"), outFolder = Path.Combine(_root, "out");
        File.WriteAllBytes(built, Body("the pack as Godot made it"));

        var entry = SceneryStore.Publish("trees-southeast", 4, SceneryStore.Desktop, built, outFolder);

        Assert.Equal("trees-southeast-4.desktop.pck", entry.File);
        byte[] json = Encoding.UTF8.GetBytes(CourseCatalog.ToJson(Array.Empty<CatalogCourse>(), new[] { entry }));
        Assert.Equal(new[] { entry }, CourseCatalog.ParseScenery(json));
        _served[entry.File] = new Queue<byte[]>(new[] { File.ReadAllBytes(Path.Combine(outFolder, entry.File)) });
        _served[CourseCatalog.FileName] = new Queue<byte[]>(new[] { json });
        var store = NewStore();
        var listed = await store.FetchCatalog();
        Assert.Equal(File.ReadAllBytes(built), File.ReadAllBytes(await store.Install(listed.Single())));

        Assert.Throws<InvalidDataException>(() => SceneryStore.Publish("Trees", 1, SceneryStore.Desktop, built, outFolder));
        Assert.Throws<InvalidDataException>(() => SceneryStore.Publish("trees", 0, SceneryStore.Desktop, built, outFolder));
        Assert.Throws<InvalidDataException>(() => SceneryStore.Publish("trees", 1, "Desk Top", built, outFolder));
    }
}
