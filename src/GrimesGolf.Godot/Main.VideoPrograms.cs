using Godot;
using GrimesGolf.Core;
using GrimesGolf.Core.Storage;
using GrimesGolf.Game.Streaming;

namespace GrimesGolf.Game;

/// <summary>
/// The programs that send the video to browser players (<see cref="VideoPrograms"/>): downloaded in the background the
/// first time remote players are switched on with video. Friends can join and play meanwhile; the video starts by
/// itself once they're here. A development run uses the ones in <c>tools/streaming/bin</c> if they're there.
/// <para>
/// Development: <c>--video-programs=url/</c> (debug builds) gets the zip from somewhere else, and uses nothing but what
/// it downloads.
/// </para>
/// </summary>
public partial class Main
{
    private VideoPrograms? _videoPrograms;
    private CancellationTokenSource? _videoDownload;
    private int _videoPercent;
    /// <summary>Why the programs couldn't be downloaded (tried again when remote players or the video are next switched on).</summary>
    private string? _videoDownloadProblem;
    private string? _devVideoPrograms;

    private VideoPrograms VideoPrograms => _videoPrograms ??=
        new VideoPrograms(Web, _devVideoPrograms ?? Core.Releases.StreamingUrl, Path.Combine(_dataFolder, "video-programs"), Core.VideoPrograms.Current);

    /// <summary>The folders with video programs in them, the first to be used first; none if they have to be downloaded.</summary>
    private IReadOnlyList<string> VideoProgramFolders()
    {
        var folders = new List<string>();
        if (_devVideoPrograms == null)
        {
            folders.Add(Path.Combine(Path.GetDirectoryName(OS.GetExecutablePath()) ?? "", "streaming"));   // beside an exported app
            folders.Add(ProjectSettings.GlobalizePath("res://../../tools/streaming/bin"));                  // a development run
        }
        folders.RemoveAll(f => !File.Exists(Path.Combine(f, VideoPrograms.ServerFile)));
        if (VideoPrograms.Here) folders.Add(VideoPrograms.Folder);
        return folders;
    }

    /// <summary>Downloads the video programs, if that isn't happening or hasn't just failed.</summary>
    private async void FetchVideoPrograms()
    {
        if (_videoDownload != null || _videoDownloadProblem != null) return;
        if (OS.GetName() != "Windows") { _videoDownloadProblem = "only from a Windows PC."; return; }
        var programs = VideoPrograms;
        var stop = _videoDownload = new CancellationTokenSource();
        _videoPercent = 0;
        Log($"Video: downloading the programs that send it ({programs.Bytes / 1e6:0} MB, only this once).");
        try
        {
            // (On a worker thread: here, every piece of the download would wait for the next frame.)
            await Task.Run(() => programs.Install(p => _videoPercent = (int)(p * 100), stop.Token));
            Log("Video: the programs are here.");
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            Log("Video: the download was stopped.");
        }
        catch (Exception e) when (e is System.Net.Http.HttpRequestException or OperationCanceledException or IOException or UnauthorizedAccessException or InvalidDataException)
        {
            _videoDownloadProblem = "couldn't download the programs that send it. Switch Video off and on to try again.";
            Log($"Video: {_videoDownloadProblem} ({e.Message})");
        }
        finally
        {
            _videoDownload = null;
            stop.Dispose();
        }
    }

    /// <summary>Nobody is waiting for the video any more.</summary>
    private void StopVideoDownload()
    {
        _videoDownload?.Cancel();
        _videoDownloadProblem = null;
    }
}
