using GrimesGolf.Core.Course;
using Xunit;

namespace GrimesGolf.Tests;

/// <summary>Which pack of tree models a course is drawn with (scenery only): by its region, and the first pack until the region's own is made.</summary>
public sealed class TreePacksTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "grimes-treepacks-" + Guid.NewGuid().ToString("N"));

    public TreePacksTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static CatalogScenery Listed(string id, int version, string platform = SceneryStore.Desktop) =>
        new(id, version, platform, SceneryStore.FileName(id, version, platform), 1, new string('a', 64));

    private static SceneryNeed Need(string id, int version = 1) => new(id, version);

    [Theory]
    [InlineData(Region.Southeast, "trees-southeast")]
    [InlineData(Region.Lowcountry, "trees-coastal-south")]
    [InlineData(Region.Tropical, "trees-tropical")]
    [InlineData(Region.Hawaii, "trees-tropical")]
    [InlineData(Region.Northeast, "trees-northeast")]
    [InlineData(Region.Plains, "trees-northeast")]
    [InlineData(Region.Links, "trees-northeast")]
    [InlineData(Region.Mountain, "trees-mountain")]
    [InlineData(Region.Desert, "trees-desert")]
    [InlineData(Region.California, "trees-pacific")]
    [InlineData(Region.PacificNorthwest, "trees-pacific")]
    [InlineData(Region.Boreal, "trees-boreal")]
    public void EachRegionHasItsPack(Region region, string pack) => Assert.Equal(pack, TreePacks.Of(region));

    [Fact]
    public void EveryRegionsPackIsATreePackWithANameAPackCanHave()
    {
        Assert.Equal("trees-southeast", TreePacks.Fallback);
        foreach (var region in Enum.GetValues<Region>())
        {
            string pack = TreePacks.Of(region);
            Assert.True(TreePacks.IsTreePack(pack), pack);
            Assert.True(CoursePack.ValidId(pack), pack);
            // (What a manifest lists is read back as the same need.)
            Assert.Equal(TreePacks.Needs(region), SceneryNeed.ParseList(string.Join(",", TreePacks.Needs(region))));
        }
        Assert.False(TreePacks.IsTreePack("turf"));
        Assert.False(TreePacks.IsTreePack("trees"));
    }

    [Fact]
    public void ARegionsTreesAreLookedForInItsPackThenTheFirstPackWhereverThatIs()
    {
        // The first pack: its own folder, then where it was before packs had folders (and still is, once downloaded).
        Assert.Equal(new[] { "scenery/trees/trees-southeast/", "scenery/trees/" }, TreePacks.Folders(Region.Southeast));
        Assert.Equal(new[] { "scenery/trees/trees-boreal/", "scenery/trees/trees-southeast/", "scenery/trees/" }, TreePacks.Folders(Region.Boreal));
        foreach (var region in Enum.GetValues<Region>())
        {
            var folders = TreePacks.Folders(region);
            Assert.Equal(TreePacks.Root + TreePacks.Of(region) + "/", folders[0]);
            Assert.Equal(TreePacks.Root, folders[^1]);
            Assert.Equal(folders.Count, folders.Distinct().Count());
        }
    }

    [Fact]
    public void ACourseIsDrawnWithItsRegionsTreesWhateverItsManifestLists()
    {
        // Most courses list nothing.
        Assert.Equal(new[] { Need("trees-southeast") }, TreePacks.Needs([], Region.Southeast));
        Assert.Equal(new[] { Need("trees-boreal") }, TreePacks.Needs([], Region.Boreal));
        // One made before its region had a pack, or given another region since, lists the wrong trees: the region's are drawn.
        Assert.Equal(new[] { Need("trees-desert") }, TreePacks.Needs([Need("trees-southeast", 2)], Region.Desert));
        // What isn't trees stays, and so does a newer version asked of the region's own pack.
        Assert.Equal(new[] { Need("turf", 2), Need("trees-southeast", 3) }, TreePacks.Needs([Need("trees-southeast", 3), Need("turf", 2)], Region.Southeast));
    }

    [Fact]
    public void UntilARegionsPackIsInTheCatalogTheFirstPackIsAskedFor()
    {
        var boreal = TreePacks.Needs(Region.Boreal);
        var onlyFirst = new[] { Listed("trees-southeast", 2) };
        Assert.Equal(new[] { Need("trees-southeast") }, TreePacks.OrFallback(boreal, onlyFirst, SceneryStore.Desktop));
        Assert.Equal(new[] { Need("trees-southeast") }, TreePacks.OrFallback(boreal, [], SceneryStore.Desktop));
        // A pack for another platform, or older than asked for, is no use either.
        Assert.Equal(new[] { Need("trees-southeast") }, TreePacks.OrFallback(boreal, [Listed("trees-boreal", 1, "ios")], SceneryStore.Desktop));
        Assert.Equal(new[] { Need("trees-southeast") }, TreePacks.OrFallback([Need("trees-boreal", 2)], [Listed("trees-boreal", 1)], SceneryStore.Desktop));

        // Once it's listed it's asked for, and the first pack isn't.
        var both = new[] { Listed("trees-southeast", 2), Listed("trees-boreal", 1) };
        Assert.Equal(boreal, TreePacks.OrFallback(boreal, both, SceneryStore.Desktop));
        // Anything else is asked for as it is, listed or not, and nothing is asked for twice.
        Assert.Equal(new[] { Need("turf", 2), Need("trees-southeast") },
            TreePacks.OrFallback([Need("turf", 2), Need("trees-southeast"), Need("trees-desert")], onlyFirst, SceneryStore.Desktop));
    }

    [Fact]
    public void ACourseOutsideTheSoutheastDownloadsTheFirstPackUntilItsOwnIsPublished()
    {
        var needs = TreePacks.Needs([], Region.Desert);
        var nothingHere = new Dictionary<string, int>();
        var haveFirst = new Dictionary<string, int> { ["trees-southeast"] = 2 };

        var catalog = new[] { Listed("trees-southeast", 2) };
        var wanted = SceneryStore.Wanted(TreePacks.OrFallback(needs, catalog, SceneryStore.Desktop), catalog, SceneryStore.Desktop, nothingHere);
        Assert.Equal("trees-southeast", Assert.Single(wanted).Id);
        Assert.Empty(SceneryStore.Wanted(TreePacks.OrFallback(needs, catalog, SceneryStore.Desktop), catalog, SceneryStore.Desktop, haveFirst));

        // The desert's own pack is published: it's downloaded, whether or not the first pack is here.
        catalog = [Listed("trees-southeast", 2), Listed("trees-desert", 1)];
        foreach (var here in new[] { nothingHere, haveFirst })
            Assert.Equal("trees-desert", Assert.Single(SceneryStore.Wanted(TreePacks.OrFallback(needs, catalog, SceneryStore.Desktop), catalog, SceneryStore.Desktop, here)).Id);
    }

    /// <summary>A copy of Deer Run with this as its manifest's <c>scenery</c> (and whatever else <paramref name="more"/> adds).</summary>
    private CoursePack DeerRunListing(string name, string more)
    {
        var deerRun = CourseLibrary.All.Single(e => e.Pack.Id == "deer-run").Pack;
        string folder = Path.Combine(_root, name);
        Directory.CreateDirectory(folder);
        foreach (var file in new[] { CoursePack.MapFile, CoursePack.GroundFile, CoursePack.TreesFile })
            File.Copy(Path.Combine(deerRun.Folder, file), Path.Combine(folder, file));
        File.WriteAllText(Path.Combine(folder, CoursePack.ManifestFile), $$"""{ "id": "{{name}}", "name": "Deer Run", "version": 1{{more}} }""");
        return CoursePack.Read(folder);
    }

    [Fact]
    public void ACourseMadeBeforePacksWereChosenByRegionNeedsNoMakingAgain()
    {
        // Nothing in its manifest: the region it's in, worked out from its files, says which trees.
        var unlisted = DeerRunListing("unlisted", "");
        Assert.Empty(unlisted.Scenery);
        Assert.Equal(Region.Southeast, unlisted.FindRegion());
        Assert.Equal(unlisted.Load().Region, unlisted.FindRegion());
        Assert.Equal(new[] { Need("trees-southeast") }, TreePacks.Needs(unlisted.Scenery, unlisted.FindRegion()));

        // A region named in the manifest is the one that counts, as for the rest of the course's look.
        var moved = DeerRunListing("moved", """, "region": "boreal", "scenery": ["trees-southeast@1"] """);
        Assert.Equal(new[] { Need("trees-boreal") }, TreePacks.Needs(moved.Scenery, moved.FindRegion()));

        // The course list finds the region the same way, before the course is loaded and after.
        var entry = new CourseLibrary.Entry(unlisted);
        Assert.Equal(Region.Southeast, entry.FindRegion());
        entry.Load();
        Assert.Equal(Region.Southeast, entry.FindRegion());
    }

    [Fact]
    public void WhichTreesAreDrawnChangesNothingAboutHowACoursePlays()
    {
        // The same course listing no pack, the first pack, and a pack that doesn't exist: the trees stand where they
        // were surveyed whichever models are drawn, so PCs with different packs can play each other.
        string plain = CourseFingerprint.Of(DeerRunListing("plain", "").Load());
        Assert.Equal(HorizonTests.DeerRunFingerprint, plain);
        Assert.Equal(plain, CourseFingerprint.Of(DeerRunListing("first", """, "scenery": ["trees-southeast@2"] """).Load()));
        Assert.Equal(plain, CourseFingerprint.Of(DeerRunListing("other", """, "scenery": ["trees-boreal@1", "turf@3"] """).Load()));
        // Regions that differ only in their trees (and colors) play the same too.
        Assert.NotEqual(TreePacks.Of(Region.Southeast), TreePacks.Of(Region.Northeast));
        Assert.Equal(plain, CourseFingerprint.Of(DeerRunListing("north", """, "region": "northeast" """).Load()));
        // But the Lowcountry has palmettos under its canopy (Understory), which a ball can hit: that is a course that
        // plays differently, and its fingerprint says so.
        Assert.NotEqual(plain, CourseFingerprint.Of(DeerRunListing("coast", """, "region": "lowcountry" """).Load()));
    }
}
