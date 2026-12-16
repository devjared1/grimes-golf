using System.IO.Compression;
using GrimesGolf.Core.Course;

namespace GrimesGolf.Core;

/// <summary>A zip of the video programs: its name on the release, and the size and SHA-256 it must have.</summary>
public sealed record VideoProgramsZip(string File, long Bytes, string Sha256);

/// <summary>
/// The programs that send the game's video to browser players (MediaMTX and ffmpeg, docs/browser-play-plan.md), which
/// most players never need: they aren't in the installer, but downloaded the first time they're wanted and kept in a
/// folder of the app's data. They're run, so only the very zip this version of the app was built for is taken: its
/// hash is here in the code, not in a list that's downloaded. <c>tools/streaming/pack-tools.ps1</c> makes the zip.
/// </summary>
/// <param name="url">Where the zip is, ending in a slash.</param>
/// <param name="root">The folder they're kept in: each zip's in a folder of its own, named after it.</param>
public sealed class VideoPrograms(HttpClient http, string url, string root, VideoProgramsZip zip)
{
    public static readonly VideoProgramsZip Current = new("video-programs-1.zip", 87_259_245, "094413d260e65198448bb4d40d7e003a79008c842ec8f44cc3c7e65c9e70b637");

    public const string ServerFile = "mediamtx.exe", EncoderFile = "ffmpeg.exe";
    /// <summary>What's taken out of the zip: the programs, their licences, and where ffmpeg's source is.</summary>
    private static readonly string[] Files = { ServerFile, "mediamtx-LICENSE.txt", EncoderFile, "ffmpeg-LICENSE.txt", "ffmpeg-SOURCE.txt", "GPL-3.0.txt" };
    private const long MaxUnpackedBytes = 1L << 30;

    /// <summary>The folder the programs are in once they're here.</summary>
    public string Folder { get; } = Path.Combine(root, Path.GetFileNameWithoutExtension(zip.File));

    public long Bytes => zip.Bytes;

    public bool Here => File.Exists(Path.Combine(Folder, ServerFile)) && File.Exists(Path.Combine(Folder, EncoderFile));

    /// <summary>
    /// Downloads and unpacks the programs. They're unpacked beside their folder and moved into place at the end, so a
    /// failure at any point leaves nothing that could be taken for them. Throws if they can't be had.
    /// </summary>
    /// <param name="progress">How far through the download, 0 to 1.</param>
    public async Task Install(Action<double>? progress = null, CancellationToken cancel = default)
    {
        Directory.CreateDirectory(root);
        string download = Path.Combine(root, ".download.zip"), fresh = Path.Combine(root, ".new");
        try
        {
            await CatalogDownload.Fetch(http, url + zip.File, download, zip.Bytes, zip.Sha256, progress, cancel);
            await Task.Run(() => Unpack(download, fresh), cancel);
            cancel.ThrowIfCancellationRequested();
            DeleteFolder(Folder);
            Directory.Move(fresh, Folder);
        }
        finally
        {
            File.Delete(download);
            DeleteFolder(fresh);
        }
    }

    private static void Unpack(string download, string into)
    {
        DeleteFolder(into);
        Directory.CreateDirectory(into);
        using var archive = ZipFile.OpenRead(download);
        long total = 0;
        foreach (var entry in archive.Entries)
        {
            // (Only the known names are written, so nothing can land outside the folder.)
            if (!Files.Contains(entry.FullName)) continue;
            if ((total += entry.Length) > MaxUnpackedBytes) throw new InvalidDataException("The download unpacks to too much.");
            entry.ExtractToFile(Path.Combine(into, entry.FullName));
        }
        if (Files.FirstOrDefault(f => !File.Exists(Path.Combine(into, f))) is { } missing)
            throw new InvalidDataException($"The download has no {missing}.");
    }

    private static void DeleteFolder(string folder)
    {
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
    }
}
