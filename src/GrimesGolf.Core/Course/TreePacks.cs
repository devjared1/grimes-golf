namespace GrimesGolf.Core.Course;

/// <summary>
/// Which pack of tree models a course is drawn with: one per part of the world (docs/regional-scenery-plan.md), each a
/// scenery pack of its own (<see cref="SceneryStore"/>) holding one <see cref="TreeCatalog"/> in a folder of its own,
/// <c>scenery/trees/&lt;pack&gt;/</c>, so several can be loaded side by side.
/// <para>
/// The pack follows the course's <see cref="Region"/>, which is worked out when the course loads, so no course says
/// which pack it wants and none needs making again when a pack is added or a region's line is moved. Until a region's
/// own pack has been made, its courses are drawn with <see cref="Fallback"/>: nothing here knows which packs exist,
/// only whether one is in the catalog (to download) and whether it's loaded (to draw).
/// </para>
/// <para>
/// Scenery only, like the catalog itself: where trees stand and how tall they are comes from the survey, so the pack
/// changes nothing about how a ball flies and is no part of a course's <see cref="CourseFingerprint"/>.
/// </para>
/// </summary>
public static class TreePacks
{
    /// <summary>The first pack (north Alabama's trees), drawn wherever a region's own isn't there.</summary>
    public const string Fallback = "trees-southeast";

    /// <summary>Where the packs' folders are in the game's project (and so in a pack), each named for its pack.</summary>
    public const string Root = "scenery/trees/";

    /// <summary>The list of a pack's models, in its folder.</summary>
    public const string CatalogFile = "trees.json";

    /// <summary>The version of a pack a course asks for when nothing says otherwise.</summary>
    private const int FirstVersion = 1;

    /// <summary>
    /// The pack a region's trees are in. Regions that grow much the same trees share one: Hawaii the tropics', the
    /// Pacific Northwest California's coast, and (having no pack of their own planned) the plains and the links the
    /// Northeast's hardwoods.
    /// </summary>
    public static string Of(Region region) => region switch
    {
        Region.Southeast => Fallback,
        Region.Lowcountry => "trees-coastal-south",
        Region.Tropical or Region.Hawaii => "trees-tropical",
        Region.Northeast or Region.Plains or Region.Links => "trees-northeast",
        Region.Mountain => "trees-mountain",
        Region.Desert => "trees-desert",
        Region.California or Region.PacificNorthwest => "trees-pacific",
        Region.Boreal => "trees-boreal",
        _ => Fallback,
    };

    /// <summary>Whether a scenery pack is one of tree models, by its name.</summary>
    public static bool IsTreePack(string id) => id.StartsWith("trees-", StringComparison.Ordinal);

    /// <summary>
    /// The folders (in the game's project, ending in a slash) to look for a region's tree models in, best first: its
    /// own pack's, then the fallback pack's, then the folder the fallback pack was in before packs had folders of
    /// their own (<c>scenery/trees/</c> itself), which is where every copy of it downloaded by then still is.
    /// </summary>
    public static IReadOnlyList<string> Folders(Region region)
    {
        var folders = new List<string>();
        if (Of(region) != Fallback) folders.Add(Root + Of(region) + "/");
        folders.Add(Root + Fallback + "/");
        folders.Add(Root);
        return folders;
    }

    /// <summary>
    /// The scenery packs a course in a region is drawn with: its region's tree pack, and whatever its manifest lists
    /// that isn't a tree pack. The trees a manifest lists are passed over (but for the version asked of the region's
    /// own pack): it was written when the course was made, for versions of the app that drew every course with the
    /// pack named there, and the region may have been given a pack, or the course another region, since.
    /// </summary>
    public static IReadOnlyList<SceneryNeed> Needs(IEnumerable<SceneryNeed> listed, Region region)
    {
        var all = listed.ToList();
        string trees = Of(region);
        int version = all.Where(n => n.Id == trees).Select(n => n.MinVersion).DefaultIfEmpty(FirstVersion).Max();
        return all.Where(n => !IsTreePack(n.Id)).Append(new SceneryNeed(trees, version)).ToList();
    }

    /// <summary>What a newly made course's manifest lists as its <c>scenery</c>: what <see cref="Needs"/> gives it, and nothing else.</summary>
    public static IReadOnlyList<SceneryNeed> Needs(Region region) => Needs([], region);

    /// <summary>
    /// These needs as the catalog can meet them: a tree pack it doesn't list for this platform (not made yet, or not
    /// at the version asked for) is asked for as the fallback pack, so the course has trees to draw meanwhile.
    /// </summary>
    public static IReadOnlyList<SceneryNeed> OrFallback(IEnumerable<SceneryNeed> needs, IEnumerable<CatalogScenery> catalog, string platform)
    {
        var listed = catalog.Where(s => s.Platform == platform).GroupBy(s => s.Id).ToDictionary(g => g.Key, g => g.Max(s => s.Version));
        return needs
            .Select(n => IsTreePack(n.Id) && n.Id != Fallback && !(listed.TryGetValue(n.Id, out int version) && version >= n.MinVersion)
                ? new SceneryNeed(Fallback, FirstVersion) : n)
            .Distinct().ToList();
    }
}
