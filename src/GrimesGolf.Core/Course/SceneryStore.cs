using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace GrimesGolf.Core.Course;

/// <summary>A scenery pack a course is drawn with, at this version or newer: <c>trees-southeast@1</c> in its manifest.</summary>
public sealed partial record SceneryNeed(string Id, int MinVersion)
{
    public override string ToString() => $"{Id}@{MinVersion}";

    /// <summary>Null if the text isn't <c>id@version</c>.</summary>
    public static SceneryNeed? Parse(string? text) =>
        text != null && Pattern().Match(text) is { Success: true } m && int.TryParse(m.Groups[2].Value, out int version) && version > 0
            ? new SceneryNeed(m.Groups[1].Value, version) : null;

    /// <summary>The needs in a comma-separated list (what can't be read is left out).</summary>
    public static IReadOnlyList<SceneryNeed> ParseList(string? list) =>
        (list ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(Parse).OfType<SceneryNeed>().ToList();

    [GeneratedRegex("^([a-z0-9]+(?:-[a-z0-9]+)*)@([0-9]{1,6})$")]
    private static partial Regex Pattern();
}

/// <summary>A scenery pack that can be downloaded, as the catalog lists it: one file per platform.</summary>
/// <param name="Platform">Whose graphics cards its textures are compressed for (<see cref="SceneryStore.Desktop"/>).</param>
/// <param name="File">The pack's name, beside the catalog.</param>
public sealed record CatalogScenery(string Id, int Version, string Platform, string File, long Bytes, string Sha256);

/// <summary>
/// Scenery packs: the big files a course is drawn with but doesn't need to play (tree models, textures), shared by
/// every course, so they're downloaded once and not once per course. Each is one file (a Godot resource pack) kept in a
/// folder of the app's data as <c>id-version.platform.pck</c>; the game loads the newest of each when it starts.
/// <para>
/// A download is checked against the catalog's size and hash before it's given its real name, so a pack here is always
/// whole. A course lists the packs it uses (<see cref="CoursePack.Scenery"/>); one is fetched again only when the
/// catalog lists a higher version than the one here.
/// </para>
/// </summary>
public sealed partial class SceneryStore(HttpClient http, string catalogUrl, string folder, string platform)
{
    /// <summary>The platform of Windows, Linux and macOS builds (BPTC and S3TC textures).</summary>
    public const string Desktop = "desktop";

    /// <summary>The scenery packs in the catalog. Throws if it can't be fetched or read.</summary>
    public async Task<IReadOnlyList<CatalogScenery>> FetchCatalog(CancellationToken cancel = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        return CourseCatalog.ParseScenery(await http.GetByteArrayAsync(catalogUrl + CourseCatalog.FileName, timeout.Token));
    }

    /// <summary>The name a pack is kept under here.</summary>
    public static string FileName(string id, int version, string platform) => $"{id}-{version}.{platform}.pck";

    private IEnumerable<(string Path, string Id, int Version)> Kept()
    {
        if (!Directory.Exists(folder)) yield break;
        foreach (var path in Directory.GetFiles(folder, "*.pck").OrderBy(p => p, StringComparer.Ordinal))
            if (KeptName().Match(Path.GetFileName(path)) is { Success: true } m && m.Groups[3].Value == platform && int.TryParse(m.Groups[2].Value, out int version))
                yield return (path, m.Groups[1].Value, version);
    }

    /// <summary>The newest pack here of each kind (for this platform): where its file is, and its version.</summary>
    public IReadOnlyDictionary<string, (string Path, int Version)> Installed() => Kept()
        .GroupBy(k => k.Id)
        .ToDictionary(g => g.Key, g => g.Select(k => (k.Path, k.Version)).MaxBy(k => k.Version));

    /// <summary>
    /// What to download for these needs: the catalog's pack of each kind (for this platform), unless the one here is
    /// already as new, or the catalog's is older than the course asks for.
    /// </summary>
    public static IReadOnlyList<CatalogScenery> Wanted(
        IEnumerable<SceneryNeed> needs, IEnumerable<CatalogScenery> catalog, string platform, IReadOnlyDictionary<string, int> installed)
    {
        var listed = catalog.Where(s => s.Platform == platform).GroupBy(s => s.Id).ToDictionary(g => g.Key, g => g.MaxBy(s => s.Version)!);
        var wanted = new List<CatalogScenery>();
        foreach (var need in needs.GroupBy(n => n.Id).Select(g => g.MaxBy(n => n.MinVersion)!).OrderBy(n => n.Id, StringComparer.Ordinal))
        {
            if (!listed.TryGetValue(need.Id, out var pack) || pack.Version < need.MinVersion) continue;
            if (installed.TryGetValue(need.Id, out int have) && have >= pack.Version) continue;
            wanted.Add(pack);
        }
        return wanted;
    }

    /// <summary>What to download for these needs, given what's here now.</summary>
    public IReadOnlyList<CatalogScenery> Wanted(IEnumerable<SceneryNeed> needs, IEnumerable<CatalogScenery> catalog) =>
        Wanted(needs, catalog, platform, Installed().ToDictionary(p => p.Key, p => p.Value.Version));

    /// <summary>
    /// Downloads a pack and keeps it. A download that doesn't match the catalog (cut short, or damaged on the way) is
    /// thrown away and tried once more before giving up; nothing is kept unless it matches.
    /// </summary>
    /// <param name="progress">How far through the download, 0 to 1.</param>
    /// <returns>Where the pack is now.</returns>
    public async Task<string> Install(CatalogScenery pack, Action<double>? progress = null, CancellationToken cancel = default)
    {
        if (pack.Platform != platform) throw new InvalidDataException($"The {pack.Id} pack is for {pack.Platform}, not {platform}.");
        Directory.CreateDirectory(folder);
        string partial = Path.Combine(folder, $".download-{pack.Id}.{platform}.pck");
        string target = Path.Combine(folder, FileName(pack.Id, pack.Version, platform));
        try
        {
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    await CatalogDownload.Fetch(http, catalogUrl + pack.File, partial, pack.Bytes, pack.Sha256, progress, cancel);
                    break;
                }
                catch (InvalidDataException) when (attempt < 2) { }
            }
            File.Move(partial, target, overwrite: true);
            return target;
        }
        finally
        {
            File.Delete(partial);
        }
    }

    /// <summary>
    /// Tidies the folder: older versions of a pack and downloads left half done go. (Not done right after an install:
    /// the game may still have the older file open.) What can't be deleted now is left for next time.
    /// </summary>
    public void Prune()
    {
        if (!Directory.Exists(folder)) return;
        var newest = Installed();
        var stale = Kept().Where(k => newest[k.Id].Path != k.Path).Select(k => k.Path)
            .Concat(Directory.GetFiles(folder, ".download-*"));
        foreach (var path in stale.ToList())
        {
            try { File.Delete(path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>Throws a pack away (one the game couldn't load), so that it's downloaded again.</summary>
    public void Discard(string path)
    {
        if (Path.GetDirectoryName(Path.GetFullPath(path)) != Path.GetFullPath(folder)) return;
        try { File.Delete(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>A built pack's entry in the catalog, with the pack copied beside it in <paramref name="outFolder"/> under its published name.</summary>
    public static CatalogScenery Publish(string id, int version, string platform, string packFile, string outFolder)
    {
        if (!CoursePack.ValidId(id)) throw new InvalidDataException($"The pack's id '{id}' isn't lower-case letters, digits and hyphens.");
        if (version <= 0) throw new InvalidDataException("The pack's version must be 1 or more.");
        if (!CourseCatalog.PlatformName().IsMatch(platform)) throw new InvalidDataException($"The platform '{platform}' isn't lower-case letters and digits.");
        byte[] bytes = File.ReadAllBytes(packFile);
        if (bytes.Length == 0) throw new InvalidDataException("The pack is empty.");
        if (bytes.Length > CourseCatalog.MaxBytes) throw new InvalidDataException($"The pack is {bytes.Length / 1e6:0} MB: the app downloads nothing over {CourseCatalog.MaxBytes / 1e6:0} MB.");
        Directory.CreateDirectory(outFolder);
        string name = FileName(id, version, platform);
        File.WriteAllBytes(Path.Combine(outFolder, name), bytes);
        return new CatalogScenery(id, version, platform, name, bytes.Length, Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant());
    }

    [GeneratedRegex("^([a-z0-9]+(?:-[a-z0-9]+)*)-([0-9]{1,6})\\.([a-z0-9]+)\\.pck$")]
    private static partial Regex KeptName();
}
