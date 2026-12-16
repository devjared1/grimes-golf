using Godot;
using GrimesGolf.Core.Course;

namespace GrimesGolf.Game;

/// <summary>
/// Scenery packs (<see cref="SceneryStore"/>): the tree models and other big files a course is drawn with, kept out of
/// the app and downloaded once into the data folder. The packs already here are loaded when the app starts; the ones a
/// course is drawn with and this PC lacks (or has an older version of) are downloaded in the background when the course
/// is loaded or installed: the tree pack of its region (<see cref="TreePacks"/>; the first pack while the catalog has
/// none for the region), and whatever else its manifest lists. Nothing waits for them: until a pack is here the scenery
/// there is gets drawn (the first pack's trees, or the built-in ones), and a pack that arrives is used by the next
/// course that's loaded.
/// <para>
/// Not on the iPad (it keeps the built-in scenery), and not in a checkout that has built the trees itself
/// (<c>tools/trees/build.ps1</c>): those are drawn as they are.
/// </para>
/// </summary>
public partial class Main
{
    private SceneryStore? _scenery;
    /// <summary>The packs whose latest version has been looked up since the app started (once is enough).</summary>
    private readonly HashSet<string> _sceneryChecked = [];
    private bool _sceneryBusy;

    private string SceneryFolder => Path.Combine(_dataFolder, "scenery");

    /// <summary>Where the catalog is. <c>--catalog=url/</c> (debug builds) gets it from somewhere else, to try courses and scenery before publishing.</summary>
    private static string CatalogUrl(string[] args) =>
        OS.IsDebugBuild() && args.FirstOrDefault(a => a.StartsWith("--catalog="))?[10..] is { Length: > 0 } url ? url : Core.Releases.CoursesUrl;

    /// <summary>Loads the scenery packs downloaded before. Before anything is drawn: what's drawn first looks for them.</summary>
    private void LoadSceneryPacks(string[] args)
    {
#if !GG_IOS
        if (ModelTrees.BuiltHere()) return;
        _scenery = new SceneryStore(Web, CatalogUrl(args), SceneryFolder, SceneryStore.Desktop);
        try
        {
            _scenery.Prune();
            foreach (var (id, pack) in _scenery.Installed()) LoadSceneryPack(id, pack.Path, pack.Version);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log($"Scenery: the packs in {SceneryFolder} can't be read ({ex.Message}); playing with the built-in scenery.");
        }
#endif
    }

    private bool LoadSceneryPack(string id, string path, int version)
    {
        // (Never over what's loaded: a pack also carries its own project's settings, which mustn't replace the app's.)
        if (ProjectSettings.LoadResourcePack(path, replaceFiles: false))
        {
            Log($"Scenery: {id} version {version} loaded.");
            return true;
        }
        Log($"Scenery: {id} version {version} can't be read; it will be downloaded again.");
        _scenery?.Discard(path);
        return false;
    }

    /// <summary>
    /// Downloads the scenery packs a course is drawn with that aren't here yet (or are older than the catalog's), in
    /// the background. While the loading screen is up it shows how far the download is.
    /// </summary>
    private async void FetchScenery(CourseLibrary.Entry course)
    {
        if (_scenery is not { } store || _sceneryBusy) return;
        _sceneryBusy = true;
        try
        {
            // (The region is read from the course's files if it isn't loaded yet: not on this thread. A course that
            // can't be read is reported when it's loaded; here it's only left without a region of its own.)
            var region = await Task.Run(() =>
            {
                try { return course.FindRegion(); }
                catch (Exception) { return Region.Southeast; }
            });
            var needs = TreePacks.Needs(course.Pack.Scenery, region).Where(n => !_sceneryChecked.Contains(n.Id)).ToList();
            if (needs.Count == 0) return;
            var catalog = await store.FetchCatalog();
            var before = store.Installed();
            foreach (var pack in store.Wanted(TreePacks.OrFallback(needs, catalog, SceneryStore.Desktop), catalog))
            {
                Log($"Scenery: downloading {pack.Id} version {pack.Version} ({pack.Bytes / 1e6:0} MB).");
                int shown = -1;
                // (On a worker thread: here, every piece of the download would wait for the next frame.)
                string path = await Task.Run(() => store.Install(pack, p =>
                {
                    int percent = (int)(p * 100);
                    if (percent == shown) return;
                    shown = percent;
                    Post(() => _hud.Loading.SetNote($"Downloading scenery for next time… {percent}%"));
                }));
                if (before.ContainsKey(pack.Id))
                    Log($"Scenery: {pack.Id} version {pack.Version} is here; it replaces the older one the next time the app starts.");
                else if (LoadSceneryPack(pack.Id, path, pack.Version))
                {
                    ModelTrees.LookAgain();
                    Log($"Scenery: {pack.Id} is ready; the next course loaded is drawn with it.");
                }
            }
            foreach (var need in needs) _sceneryChecked.Add(need.Id);
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or TaskCanceledException or IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Log($"Scenery: couldn't download it ({ex.Message}); playing with the scenery that's here.");
        }
        finally
        {
            _sceneryBusy = false;
            Post(() => _hud.Loading.SetNote(null));
        }
    }
}
