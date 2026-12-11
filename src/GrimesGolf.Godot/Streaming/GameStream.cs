using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Threading.Channels;

namespace GrimesGolf.Game.Streaming;

/// <summary>Where the game window's picture is on the desktop, in pixels from the primary screen's top left.</summary>
public sealed record StreamRegion(int X, int Y, int Width, int Height);

/// <summary>A TURN server, for viewers whose network won't let the video through directly.</summary>
public sealed record TurnServer(string Url, string User, string Password);

/// <summary>
/// The video of the game for browser players (docs/browser-play-plan.md, B4): ffmpeg captures the game window
/// and encodes it on the graphics card, and MediaMTX serves that to browsers as WebRTC. The window itself is
/// captured (Windows.Graphics.Capture, ffmpeg's gfxcapture), so the video is the game whatever is in front of it;
/// an ffmpeg without that (before 8.0) captures the window's part of the desktop instead, with whatever covers it.
/// Both are
/// separate programs, started and watched here and stopped with the game; nothing of either is opened to the
/// network but the video itself (UDP <see cref="IcePort"/>): the handshake comes through the relay to
/// <see cref="WhepAddress"/> on this PC only.
/// <para>
/// Everything runs on a background task. If ffmpeg stops (the window moved, the screen locked) it is started again;
/// <see cref="Live"/> says whether frames are going out right now.
/// </para>
/// </summary>
public sealed class GameStream : IDisposable
{
    public const int RtspPort = 8554, WhepPort = 8889, IcePort = 8189;
    public const string Stun = "stun:stun.l.google.com:19302";
    public static readonly Uri WhepAddress = new($"http://127.0.0.1:{WhepPort}/game/whep");

    private readonly string _workFolder;
    private readonly string? _mediaMtx;
    private readonly string _ffmpeg;
    private readonly Action<string> _log;
    private readonly CancellationTokenSource _stop = new();
    private readonly object _gate = new();
    private readonly string _secret = Guid.NewGuid().ToString("N");
    private Process? _server, _encoder;
    private StreamRegion _region = new(0, 0, 1280, 720);
    private long _window;
    /// <summary>The game's sound, as it's handed over: samples a second (0 = the video has no sound).</summary>
    private int _audioRate;
    /// <summary>Sound waiting to go to ffmpeg. Short: if ffmpeg isn't taking it, the oldest goes, never the game's frame rate.</summary>
    private readonly Channel<byte[]> _audio = Channel.CreateBounded<byte[]>(new BoundedChannelOptions(64) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });
    /// <summary>The window itself is captured, not its part of the desktop (null until ffmpeg has been asked whether it can).</summary>
    private static bool? _windowCapture;
    private int _height = 720, _fps = 30;
    private TurnServer? _turn;
    private volatile bool _restartEncoder;
    private static string? _encoderName;

    /// <summary>Frames are being captured and sent to the video server.</summary>
    public bool Live { get; private set; }
    /// <summary>The frame rate ffmpeg reports.</summary>
    public double Fps { get; private set; }
    /// <summary>Why there is no video (null while there's nothing wrong).</summary>
    public string? Problem { get; private set; }

    /// <param name="workFolder">Where the video server's settings and both programs' logs go.</param>
    /// <param name="toolFolders">Where to look for mediamtx.exe and ffmpeg.exe (ffmpeg is also looked for on the PATH).</param>
    public GameStream(string workFolder, IEnumerable<string> toolFolders, Action<string> log)
    {
        _workFolder = workFolder;
        _log = log;
        var folders = toolFolders.ToList();
        _mediaMtx = folders.Select(f => Path.Combine(f, "mediamtx.exe")).FirstOrDefault(File.Exists);
        _ffmpeg = folders.Select(f => Path.Combine(f, "ffmpeg.exe")).FirstOrDefault(File.Exists) ?? "ffmpeg";
        if (_mediaMtx == null) Problem = "The video server (mediamtx.exe) isn't installed: run tools/streaming/get-tools.ps1.";
    }

    /// <summary>Starts the video: <paramref name="height"/> lines (720 or 1080; never more than the window has) at <paramref name="fps"/>.</summary>
    /// <param name="window">The game window's handle (HWND).</param>
    /// <param name="audioRate">The rate of the sound <see cref="WriteAudio"/> will be given, which must then come all the time (0 = no sound).</param>
    public void Start(StreamRegion region, long window, int height, int fps, TurnServer? turn, int audioRate = 0)
    {
        if (_mediaMtx == null) { _log(Problem!); return; }
        (_region, _window, _height, _fps, _turn, _audioRate) = (region, window, height, fps, turn, audioRate);
        _ = Task.Run(RunAsync);
    }

    /// <summary>The game's sound since the last call: 16-bit stereo, at the rate given to <see cref="Start"/>. Never waits.</summary>
    public void WriteAudio(byte[] pcm)
    {
        if (_audioRate > 0 && _encoder != null) _audio.Writer.TryWrite(pcm);
    }

    /// <summary>Hands the sound to this ffmpeg for as long as it runs.</summary>
    private async Task PumpAudioAsync(Process ffmpeg, CancellationToken ct)
    {
        try
        {
            while (_audio.Reader.TryRead(out _)) { }   // (what was left from the one before)
            var to = ffmpeg.StandardInput.BaseStream;
            while (!ffmpeg.HasExited)
            {
                byte[] pcm = await _audio.Reader.ReadAsync(ct);
                await to.WriteAsync(pcm, ct);
            }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or InvalidOperationException or ObjectDisposedException) { }
    }

    /// <summary>The game window moved or changed size: capture from where it is now (a move alone doesn't matter when the window itself is captured).</summary>
    public void MoveTo(StreamRegion region)
    {
        if (region == _region) return;
        bool sameSize = region.Width == _region.Width && region.Height == _region.Height;
        _region = region;
        if (!(sameSize && _windowCapture == true)) _restartEncoder = true;
    }

    private async Task RunAsync()
    {
        var ct = _stop.Token;
        try
        {
            Directory.CreateDirectory(_workFolder);
            StopLeftOvers();
            string config = Path.Combine(_workFolder, "mediamtx.yml");
            File.WriteAllText(config, ServerSettings());
            while (!ct.IsCancellationRequested)
            {
                var server = StartProcess(_mediaMtx!, $"\"{config}\"", "mediamtx", null);
                lock (_gate) _server = server;
                await Task.Delay(1000, ct);
                string? encoder = await FindEncoderAsync(ct);
                _windowCapture ??= await CanCaptureWindowAsync(ct);
                while (!ct.IsCancellationRequested && !server.HasExited)
                {
                    var region = _region;
                    _restartEncoder = false;
                    var ffmpeg = StartProcess(_ffmpeg, CaptureArguments(region, encoder), "ffmpeg", OnProgress, takesInput: _audioRate > 0);
                    lock (_gate) _encoder = ffmpeg;
                    if (_audioRate > 0) _ = PumpAudioAsync(ffmpeg, ct);
                    var started = DateTime.UtcNow;
                    bool everLive = false;
                    while (!ct.IsCancellationRequested && !ffmpeg.HasExited && !server.HasExited && !_restartEncoder)
                    {
                        await Task.Delay(250, ct);
                        everLive |= Live;
                        if (!Live && Problem == null && DateTime.UtcNow - started > TimeSpan.FromSeconds(15))
                            Problem = $"ffmpeg is running but has sent no video. See {Path.Combine(_workFolder, "ffmpeg.log")}";
                    }
                    Live = false;
                    Fps = 0;
                    bool failed = ffmpeg.HasExited;
                    Kill(ffmpeg);
                    if (failed && !ct.IsCancellationRequested && _windowCapture == true && !everLive)
                    {
                        // Capturing the window didn't work on this PC (an old Windows, a graphics driver): the desktop always does.
                        _windowCapture = false;
                        _log("Video: couldn't capture the game window itself; capturing its part of the screen instead, so keep the game in front.");
                    }
                    else if (failed && !ct.IsCancellationRequested)
                    {
                        Problem = $"ffmpeg stopped. See {Path.Combine(_workFolder, "ffmpeg.log")}";
                        _log($"Video: {Problem} Trying again.");
                        await Task.Delay(3000, ct);
                    }
                }
                if (!ct.IsCancellationRequested)
                {
                    Problem = $"The video server stopped. See {Path.Combine(_workFolder, "mediamtx.log")}";
                    _log($"Video: {Problem} Starting it again.");
                    await Task.Delay(3000, ct);
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // (Win32Exception: a program couldn't be started at all, e.g. ffmpeg isn't installed.)
            Problem = e is System.ComponentModel.Win32Exception ? $"Couldn't start the video: {e.Message} Is ffmpeg installed (winget install Gyan.FFmpeg)?"
                                                                : $"Couldn't start the video: {e.Message}";
            _log($"Video: {Problem}");
        }
        finally
        {
            Live = false;
            StopProcesses();
        }
    }

    /// <summary>ffmpeg's progress report: a "frame=123" line among others, twice a second.</summary>
    private void OnProgress(string line)
    {
        if (line.StartsWith("frame=") && int.TryParse(line.AsSpan(6).Trim(), out int frames) && frames > 0)
        {
            if (!Live) _log("Video: streaming.");
            Live = true;
            Problem = null;
        }
        else if (line.StartsWith("fps=") && double.TryParse(line.AsSpan(4).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double fps)) Fps = fps;
    }

    /// <summary>MediaMTX's settings: only ffmpeg on this PC may publish (a password made up for this run), and offers are taken from this PC only.</summary>
    private string ServerSettings()
    {
        var s = new StringBuilder();
        s.AppendLine("logLevel: info");
        s.AppendLine("rtsp: true");
        s.AppendLine("rtspTransports: [tcp]");
        s.AppendLine($"rtspAddress: 127.0.0.1:{RtspPort}");
        foreach (string off in new[] { "rtmp", "hls", "srt", "moq", "api", "metrics", "pprof", "playback" }) s.AppendLine($"{off}: false");
        s.AppendLine("webrtc: true");
        s.AppendLine($"webrtcAddress: 127.0.0.1:{WhepPort}");
        s.AppendLine($"webrtcLocalUDPAddress: :{IcePort}");
        // STUN tells MediaMTX this PC's public address, so a viewer outside the house can reach it without a forwarded port.
        s.AppendLine("webrtcICEServers2:");
        s.AppendLine($"  - url: {Stun}");
        if (_turn is { } turn)
        {
            s.AppendLine($"  - url: {Yaml(turn.Url)}");
            s.AppendLine($"    username: {Yaml(turn.User)}");
            s.AppendLine($"    password: {Yaml(turn.Password)}");
        }
        s.AppendLine("authInternalUsers:");
        s.AppendLine("  - user: publisher");
        s.AppendLine($"    pass: {_secret}");
        s.AppendLine("    ips: [\"127.0.0.1\", \"::1\"]");
        s.AppendLine("    permissions:");
        s.AppendLine("      - action: publish");
        s.AppendLine("        path: game");
        s.AppendLine("  - user: any");
        s.AppendLine("    pass:");
        s.AppendLine("    ips: []");
        s.AppendLine("    permissions:");
        s.AppendLine("      - action: read");
        s.AppendLine("        path: game");
        s.AppendLine("paths:");
        s.AppendLine("  game:");
        s.AppendLine("    source: publisher");
        return s.ToString();
    }

    private static string Yaml(string value) => "'" + value.Replace("'", "''") + "'";

    /// <summary>
    /// The H.264 encoder to use, found by trying each once: the graphics card's (NVIDIA, then AMD, then Intel), or
    /// failing those one that runs on the processor (x264 if this ffmpeg has it; an LGPL build has OpenH264 instead).
    /// Null = none works.
    /// </summary>
    private async Task<string?> FindEncoderAsync(CancellationToken ct)
    {
        if (_encoderName != null) return _encoderName.Length == 0 ? null : _encoderName;
        foreach (string name in new[] { "h264_nvenc", "h264_amf", "h264_qsv", "libx264", "libopenh264" })
        {
            using var p = Process.Start(new ProcessStartInfo(_ffmpeg,
                $"-hide_banner -nostdin -loglevel error -f lavfi -i color=black:s=1280x720:r=30 -frames:v 5 -c:v {name} -f null -")
            { CreateNoWindow = true, UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true })!;
            _ = p.StandardError.ReadToEndAsync(ct);
            _ = p.StandardOutput.ReadToEndAsync(ct);
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(TimeSpan.FromSeconds(15));
            try { await p.WaitForExitAsync(limit.Token); }
            catch (OperationCanceledException) { Kill(p); ct.ThrowIfCancellationRequested(); continue; }
            if (p.ExitCode != 0) continue;
            _log(name.StartsWith("lib") ? $"Video: no graphics-card encoder works here (tried NVIDIA, AMD and Intel); the processor encodes ({name}), which costs frame rate."
                                        : $"Video: encoding with {name}.");
            return _encoderName = name;
        }
        _log("Video: this ffmpeg has no H.264 encoder that works here.");
        _encoderName = "";
        return null;
    }

    /// <summary>Whether this ffmpeg can capture a window by its handle (gfxcapture, new in ffmpeg 8.0).</summary>
    private async Task<bool> CanCaptureWindowAsync(CancellationToken ct)
    {
        using var p = Process.Start(new ProcessStartInfo(_ffmpeg, "-hide_banner -h filter=gfxcapture")
        { CreateNoWindow = true, UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true })!;
        _ = p.StandardError.ReadToEndAsync(ct);
        string help = await p.StandardOutput.ReadToEndAsync(ct);
        bool can = _window != 0 && help.Contains("hwnd");
        if (!can) _log("Video: this ffmpeg is too old to capture the game window itself (8.0 or later can); capturing its part of the screen, so keep the game in front.");
        return can;
    }

    /// <summary>ffmpeg's arguments: the game window (or its part of the desktop), scaled, encoded for a browser (no B-frames, a keyframe every 2 s, tuned for delay), to the video server.</summary>
    private string CaptureArguments(StreamRegion region, string? encoder)
    {
        int width = region.Width / 2 * 2, height = region.Height / 2 * 2;
        int lines = Math.Min(_height, height) / 2 * 2;
        string bitrate = lines > 720 ? "6M" : "3M";
        string encode = encoder switch
        {
            "h264_nvenc" => "-c:v h264_nvenc -preset p4 -tune ull -rc cbr",
            "h264_amf" => "-c:v h264_amf -usage ultralowlatency -rc cbr",
            "h264_qsv" => "-c:v h264_qsv -preset veryfast -low_power 1",
            "libopenh264" => "-c:v libopenh264 -rc_mode bitrate -allow_skip_frames 1",
            _ => "-c:v libx264 -preset ultrafast -tune zerolatency -profile:v baseline",
        };
        string capture = _windowCapture == true
            ? $"-f lavfi -i \"gfxcapture=hwnd={_window}:capture_cursor=0:max_framerate={_fps},hwdownload,format=bgra\""
            : $"-f gdigrab -framerate {_fps} -draw_mouse 0 -offset_x {region.X} -offset_y {region.Y} -video_size {width}x{height} -i desktop";
        // The sound comes in on standard input as the game plays it. (Not stamped with the time it arrives, as the picture is:
        // ffmpeg then sends none of it.)
        string sound = _audioRate > 0 ? $"-f s16le -ar {_audioRate} -ac 2 -i pipe:0 " : "-nostdin ";
        string soundOut = _audioRate > 0 ? "-c:a libopus -b:a 64k -application lowdelay -frame_duration 20 -af aresample=async=1 " : "";
        return $"-hide_banner -nostats -loglevel warning -progress pipe:1 -stats_period 0.5 {sound}-use_wallclock_as_timestamps 1 {capture} " +
               $"-vf \"scale=-2:{lines},format=nv12\" {soundOut}{encode} -b:v {bitrate} -maxrate {bitrate} -bufsize {bitrate} -g {_fps * 2} -bf 0 " +
               $"-f rtsp -rtsp_transport tcp -pkt_size 1200 rtsp://publisher:{_secret}@127.0.0.1:{RtspPort}/game";
    }

    /// <summary>Starts a program with no window, its output kept in a log file (and its standard output given to <paramref name="onLine"/>).</summary>
    private Process StartProcess(string exe, string arguments, string name, Action<string>? onLine, bool takesInput = false)
    {
        var p = new Process
        {
            StartInfo = new ProcessStartInfo(exe, arguments)
            {
                CreateNoWindow = true, UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true,
                RedirectStandardInput = takesInput, WorkingDirectory = _workFolder,
            },
        };
        string logPath = Path.Combine(_workFolder, $"{name}.log");
        var log = new StreamWriter(logPath, append: false) { AutoFlush = true };
        var gate = new object();
        void Write(string? line)
        {
            if (line == null) return;
            lock (gate) { try { log.WriteLine(line); } catch (ObjectDisposedException) { } }
        }
        p.ErrorDataReceived += (_, e) => Write(e.Data);
        p.OutputDataReceived += (_, e) =>
        {
            if (e.Data == null) return;
            if (onLine != null) onLine(e.Data); else Write(e.Data);
        };
        p.EnableRaisingEvents = true;
        p.Exited += (_, _) => { lock (gate) log.Dispose(); };
        p.Start();
        ChildProcesses.Tie(p);   // so it can't outlive the game, however the game ends
        p.BeginErrorReadLine();
        p.BeginOutputReadLine();
        return p;
    }

    /// <summary>
    /// A video server left running by a copy of the game that didn't close properly would hold the ports (and its
    /// ffmpeg stops once it's gone).
    /// </summary>
    private void StopLeftOvers()
    {
        foreach (var p in Process.GetProcessesByName("mediamtx"))
        {
            try
            {
                if (string.Equals(p.MainModule?.FileName, _mediaMtx, StringComparison.OrdinalIgnoreCase)) { Kill(p); p.WaitForExit(3000); }
            }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
            finally { p.Dispose(); }
        }
    }

    private static void Kill(Process p)
    {
        try { if (!p.HasExited) p.Kill(entireProcessTree: true); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    }

    private void StopProcesses()
    {
        lock (_gate)
        {
            if (_encoder != null) Kill(_encoder);
            if (_server != null) Kill(_server);
            _encoder = _server = null;
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        StopProcesses();
    }
}
