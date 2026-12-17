using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using GrimesGolf.Core;
using Xunit;

namespace GrimesGolf.Tests;

public sealed class VideoProgramsTests : IDisposable
{
    private static readonly string[] All = { "mediamtx.exe", "mediamtx-LICENSE.txt", "ffmpeg.exe", "ffmpeg-LICENSE.txt", "ffmpeg-SOURCE.txt", "GPL-3.0.txt" };
    private readonly string _root = Path.Combine(Path.GetTempPath(), "grimes-video-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private sealed class Server(byte[]? body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel) =>
            Task.FromResult(body != null && request.RequestUri!.ToString() == "https://video.test/programs-7.zip"
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) } : new HttpResponseMessage(HttpStatusCode.NotFound));
    }

    private static byte[] Zip(params string[] names)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var name in names)
            {
                using var writer = new StreamWriter(archive.CreateEntry(name).Open());
                writer.Write($"this is {name}");
            }
        return stream.ToArray();
    }

    /// <summary>The programs as listed, and a server that answers with <paramref name="served"/>.</summary>
    private VideoPrograms Programs(byte[] listed, byte[]? served) =>
        new(new HttpClient(new Server(served)), "https://video.test/", _root,
            new VideoProgramsZip("programs-7.zip", listed.Length, Convert.ToHexString(SHA256.HashData(listed)).ToLowerInvariant()));

    [Fact]
    public async Task TheProgramsAndTheirLicencesAreKept()
    {
        byte[] zip = Zip([.. All, "../outside.txt", "extra.exe"]);
        var programs = Programs(zip, zip);
        Assert.False(programs.Here);
        double last = 0;

        await programs.Install(p => last = p);

        Assert.True(programs.Here);
        Assert.Equal(1.0, last);
        Assert.Equal(Path.Combine(_root, "programs-7"), programs.Folder);
        Assert.Equal(All.Order(), Directory.GetFiles(programs.Folder).Select(f => Path.GetFileName(f)!).Order());
        Assert.Equal("this is ffmpeg.exe", File.ReadAllText(Path.Combine(programs.Folder, "ffmpeg.exe")));
        Assert.Equal(new[] { programs.Folder }, Directory.GetFileSystemEntries(_root));
    }

    [Fact]
    public async Task AnyOtherZipIsRefusedAndNothingIsKept()
    {
        byte[] zip = Zip(All), other = Zip([.. All, "more.txt"]);
        byte[] changed = (byte[])zip.Clone();
        changed[40] ^= 1;
        foreach (var served in new[] { other, changed, zip[..^5] })
        {
            var programs = Programs(zip, served);
            await Assert.ThrowsAsync<InvalidDataException>(() => programs.Install());
            Assert.False(programs.Here);
            Assert.Empty(Directory.GetFileSystemEntries(_root));
        }
    }

    [Fact]
    public async Task AZipWithoutALicenceOrThatIsntThereLeavesNothing()
    {
        byte[] zip = Zip(All.Where(f => f != "ffmpeg-LICENSE.txt").ToArray());
        await Assert.ThrowsAsync<InvalidDataException>(() => Programs(zip, zip).Install());
        await Assert.ThrowsAsync<HttpRequestException>(() => Programs(zip, null).Install());
        Assert.Empty(Directory.GetFileSystemEntries(_root));
    }

    [Fact]
    public async Task StoppingItLeavesNothing()
    {
        byte[] zip = Zip(All);
        using var stop = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Programs(zip, zip).Install(_ => stop.Cancel(), stop.Token));
        Assert.Empty(Directory.GetFileSystemEntries(_root));
    }

    [Fact]
    public void TheZipTheAppAsksForIsNamedInFull()
    {
        Assert.Matches("^video-programs-[0-9]+\\.zip$", VideoPrograms.Current.File);
        Assert.Matches("^[0-9a-f]{64}$", VideoPrograms.Current.Sha256);
        Assert.InRange(VideoPrograms.Current.Bytes, 1_000_000, 200_000_000);
    }
}
