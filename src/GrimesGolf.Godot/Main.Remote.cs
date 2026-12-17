using Godot;
using GrimesGolf.Core;
using GrimesGolf.Core.Course;
using GrimesGolf.Core.Garmin;
using GrimesGolf.Core.Monitors;
using GrimesGolf.Core.Storage;
using GrimesGolf.Game.Streaming;
using GrimesGolf.Online.Remote;
using GrimesGolf.Online.Transport;

namespace GrimesGolf.Game;

/// <summary>
/// Browser play (docs/browser-play-plan.md, B3): friends join this PC's round from a web page, each hitting into
/// their own launch monitor, which the page passes on through the relay. A remote player is an ordinary hot-seat
/// player whose shots come from their own monitor: the same sessions run as for a monitor on this PC
/// (<see cref="RemoteSquareLink"/>, <see cref="RemoteR10Link"/>), and their shots go into <see cref="ShowShot"/> like
/// any other.
/// <para>
/// The turn decides everything: only the monitor of the player up can hit (this PC's for a player here, the page's
/// for a remote one), that monitor is the one sent the club and hand, and only that player's page has working
/// buttons. A remote player is tied to their row in the player list by name: rename or remove the row and the page
/// is in the lobby without playing.
/// </para>
/// <para>
/// Things drop (B5), and a player keeps their place through all of it. A browser is known by a name it made up for
/// itself, kept in the settings beside the row it plays: its page reloading, the relay restarting (which numbers
/// every page afresh) or the game itself restarting in the middle of a round all bring the same browser back to the
/// same row. The lobby's code and this PC's secret for it are kept too, so the game opens the same lobby again and
/// the friends' pages, which keep trying, find it.
/// </para>
/// <para>
/// They watch the game as video (B4): <see cref="GameStream"/> captures this window and serves it as WebRTC, and a
/// page's offer for it comes through the relay to the video server on this PC.
/// </para>
/// Development: <c>--remote-players</c> turns it on at start (with <c>--relay=ws://localhost:5080/ws</c>);
/// <c>--turn=turn:host:3478,user,password</c> gives a TURN server for this run.
/// </summary>
public partial class Main
{
    /// <summary>The lobby friends' pages join (null = remote players are off).</summary>
    private RemoteHost? _remote;
    private RelayClient? _remoteLink;
    private Uri? _remoteRelay;
    private string? _remoteCode;
    private string _remoteStatus = "";
    /// <summary>The friends playing, by their browser (<see cref="RemoteSeat.PageId"/>).</summary>
    private readonly Dictionary<string, RemotePlayer> _remotePlayers = new();
    /// <summary>The remote player who was up last frame (null = someone at this PC, or nobody).</summary>
    private RemotePlayer? _remoteWasUp;
    private bool _devRemote;
    /// <summary>The video of this window for the pages (null = off, or remote players are off).</summary>
    private GameStream? _stream;
    private WhepClient? _whep;
    private double _streamCheckIn;
    private StreamRegion? _streamRegion;
    private TurnServer? _devTurn;
    /// <summary>Listens to everything the game plays, for the video's sound (null while there's no video).</summary>
    private AudioEffectCapture? _streamSound;

    /// <summary>A friend on a page: their seat in the lobby, the player they are in the list, and their monitor.</summary>
    private sealed class RemotePlayer(RemoteSeat seat, string golferName)
    {
        public readonly RemoteSeat Seat = seat;
        /// <summary>The name of their row in the player list.</summary>
        public string GolferName = golferName;
        /// <summary>The name their page last gave: a different one in a later hello is the player renaming themselves there.</summary>
        public string Asked = seat.Name;
        /// <summary>A name they've asked for and not yet been given (it waits for the ball to be at rest).</summary>
        public string? Rename;
        public readonly CancellationTokenSource Stop = new();
        public volatile ILaunchMonitorSession? Session;
        /// <summary>The club and hand their monitor was last given (a new connection starts with them).</summary>
        public volatile string Club = "I7";
        public volatile bool LeftHanded;
        /// <summary>Their monitor is connected and talking, and ready for a shot (or why not).</summary>
        public bool Live, Ready;
        public string NotReady = "Not ready";

        public bool CantPutt => Seat.Monitor == "r10";
        public string MonitorLabel => Seat.Monitor == "r10" ? "Garmin R10" : "Square";

        /// <summary>What the Ready light says while they're up and can't hit yet.</summary>
        public string Waiting => !Seat.Present ? $"{GolferName}'s browser is away (to play on without them: Menu > Add / Remove Players)"
                               : !Live ? $"Waiting for {GolferName}'s monitor"
                               : NotReady;
    }

    /// <summary>The player whose shot the game is waiting for (null on the menus, while loading, and online).</summary>
    private Golfer? PlayerUp =>
        _loading || _online != null || _hud.MainMenu.IsOpen ? null : _courseMode ? _match?.Golfer : RangeGolfer;

    private RemotePlayer? RemoteFor(Golfer? golfer) =>
        golfer == null || _remote == null ? null
        : _remotePlayers.Values.FirstOrDefault(p => p.GolferName.Equals(golfer.Name, StringComparison.OrdinalIgnoreCase));

    /// <summary>The remote player who is up right now (null = someone at this PC).</summary>
    private RemotePlayer? RemoteUp => RemoteFor(PlayerUp);

    /// <summary>Shots come from a launch monitor, not the screen: this PC's, or the remote player's who is up.</summary>
    private bool ShotsFromMonitor => _monitorLive || RemoteUp != null;

    private void SetupRemote(string[] args)
    {
        // (The video can only be sent from Windows.)
        _hud.MainMenu.SetRemoteAvailable(OS.GetName() == "Windows" || OS.IsDebugBuild());
        _hud.MainMenu.RemotePicked += on => { if (on) StartRemote(); else StopRemote(); };
        _hud.MainMenu.RemoteVideoPicked += video =>
        {
            SaveSettingsAlways(_settings with { RemoteVideo = video });
            if (video == RemoteVideo.Off) StopVideoDownload();
            if (_remote != null) { StopStream(); StartStream(); }
            ShowRemoteInMenu();
        };
        _devRemote = OS.IsDebugBuild() && args.Contains("--remote-players");
        if (OS.IsDebugBuild() && args.FirstOrDefault(a => a.StartsWith("--turn="))?[7..].Split(',') is { Length: 3 } turn)
            _devTurn = new TurnServer(turn[0], turn[1], turn[2]);
        if (OS.IsDebugBuild() && args.FirstOrDefault(a => a.StartsWith("--video-programs="))?[17..] is { Length: > 0 } programs) _devVideoPrograms = programs;
        if (_devRemote) Post(StartRemote);   // once the rest of the start-up has run
    }

    // ---- the lobby -----------------------------------------------------------------------------

    private void StartRemote()
    {
        if (_remote != null) return;
        if (_online != null) { _hud.Toast("Not while playing online", UiTheme.Warn); return; }
        if (!TryRelay(_settings.RelayUrl ?? _devRelay ?? "", out var uri))
        {
            _remoteStatus = "Needs the relay's address: enter it under Online Round on the main menu first.";
            ShowRemoteInMenu();
            return;
        }
        _remoteRelay = uri;
        _remoteCode = null;
        _remoteStatus = "Connecting to the relay…";
        // The lobby from before if there is one (the game was closed, or fell over, with remote players on): the same code, so
        // the link friends have still works. The relay gives a host its own code back, or a new lobby under it if it's free.
        var before = _settings.BrowserLobby is { } b && b.Relay == uri.ToString() && DateTime.UtcNow - b.Opened < BrowserLobbyLife ? b : null;
        string token = before?.Token ?? Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
        _remoteToken = token;
        _remoteOpened = before?.Opened ?? DateTime.UtcNow;
        var link = new RelayClient(RelayClient.WebSocketTo(uri), RelayRole.Host, before?.Code, token);
        var host = new RemoteHost(link, m => Post(() => Log($"Remote: {m}")));
        _remoteLink = link;
        _remote = host;
        link.Event += e => Post(() => { if (_remote == host) OnRemoteLink(e); });
        host.PageJoined += seat => Post(() => { if (_remote == host) OnRemoteJoined(seat); });
        host.PageLeft += seat => Post(() =>
        {
            if (_remote == host && PlayerOn(seat) is { } p) _hud.Toast($"{p.GolferName}'s browser disconnected", UiTheme.Warn);
        });
        host.Pressed += (seat, command) => Post(() => { if (_remote == host) OnRemotePressed(seat, command); });
        host.Refused += (seat, why) => Post(() =>
        {
            if (_remote != host || PlayerOn(seat) is not { } p) return;
            _hud.Toast($"{p.GolferName} hit out of turn", UiTheme.Ink);
            Log($"Remote: {p.GolferName}'s shot wasn't counted. {why}");
        });
        link.Start();
        Log("Remote players: opening a lobby.");
        StartStream();
        ShowRemoteInMenu();
    }

    /// <summary>Remote players off: their monitors are let go, their pages told, and their rows leave the player list.</summary>
    private void StopRemote(string? why = null)
    {
        var host = _remote;
        if (host == null)
        {
            _remoteStatus = "";
            ShowRemoteInMenu();
            return;
        }
        var names = _remotePlayers.Values.Select(p => p.GolferName).ToList();
        foreach (var p in _remotePlayers.Values)
        {
            host.Say(p.Seat.Peer, "The host has stopped taking remote players.");
            p.Stop.Cancel();
        }
        _remotePlayers.Clear();
        StopStream();
        StopVideoDownload();
        _remote = null;
        _remoteWasUp = null;
        _remoteCode = null;
        _remoteStatus = why ?? "";
        var link = _remoteLink;
        _remoteLink = null;
        // Let the goodbyes (and each monitor's release) go out before the connection closes.
        GetTree().CreateTimer(1).Timeout += () => { host.Dispose(); link?.Dispose(); };
        _hud.SetOnlineLine(null, false);
        _hud.SetMonitorLive(_monitorLive);
        // Switched off (or closed by the relay): the lobby isn't one to come back to. Their rows go too, but not out of a round
        // being played: there they play on at this PC (and are off the list the next time the game starts).
        _settings = _settings with { BrowserLobby = null };
        if (_match == null || !_courseMode)
        {
            var left = _settings.Golfers.Where(g => !names.Contains(g.Name, StringComparer.OrdinalIgnoreCase)).ToList();
            _settings = _settings with { BrowserPlayers = null };
            if (left.Count > 0 && left.Count != _settings.Golfers.Count)
            {
                EditMenuPlayers(left);
                _hud.MainMenu.RemovePlayerRows(names);
            }
            else SaveSettingsAlways(_settings);
        }
        else SaveSettingsAlways(_settings);
        Log(why == null ? "Remote players: off." : $"Remote players: {why}");
        ShowRemoteInMenu();
    }

    private void OnRemoteLink(LinkEvent e)
    {
        switch (e)
        {
            case LinkEvent.Opened o:
                _remoteCode = o.Code;
                _remoteStatus = "";
                string link = RemoteLinkText();
                if (_remoteRelay != null && _remoteToken != null)
                    SaveSettingsAlways(_settings with { BrowserLobby = new BrowserLobby(_remoteRelay.ToString(), o.Code, _remoteToken, _remoteOpened) });
                Log($"Remote players: lobby {o.Code}{(o.Resumed ? " (back)" : "")}. Friends open {link}");
                if (!o.Resumed)
                {
                    DisplayServer.ClipboardSet(link);
                    _hud.Toast($"Remote players: code {o.Code} (link copied)", UiTheme.Accent);
                }
                break;
            case LinkEvent.Lost l:
                _remoteStatus = "The relay connection dropped: reconnecting…";
                Log($"Remote players: relay connection lost ({l.Reason}).");
                break;
            case LinkEvent.Closed c:
                StopRemote($"The lobby closed: {c.Reason}");
                break;
        }
        ShowRemoteInMenu();
    }

    /// <summary>The address friends open: the relay's own page, with the lobby code.</summary>
    private string RemoteLinkText() =>
        _remoteRelay is { } relay && _remoteCode is { } code
            ? new UriBuilder(relay) { Scheme = relay.Scheme == "wss" ? "https" : "http", Path = "/play/", Fragment = code }.Uri.ToString()
            : "";

    // ---- video --------------------------------------------------------------------------------

    private TurnServer? Turn =>
        _devTurn ?? (_settings is { TurnUrl: { Length: > 0 } url } ? new TurnServer(url, _settings.TurnUser ?? "", _settings.TurnPassword ?? "") : null);

    /// <summary>This window's picture on the desktop, as ffmpeg's screen capture counts it (null while it's minimized).</summary>
    private StreamRegion? WindowRegion()
    {
        var window = GetWindow();
        if (window.Mode == Window.ModeEnum.Minimized) return null;
        var at = window.Position - DisplayServer.ScreenGetPosition(DisplayServer.GetPrimaryScreen());
        var size = window.Size;
        return size.X < 320 || size.Y < 180 ? null : new StreamRegion(at.X, at.Y, size.X, size.Y);
    }

    private void StartStream()
    {
        if (_remote == null || _stream != null || _settings.RemoteVideo == RemoteVideo.Off) return;
        if (WindowRegion() is not { } region) return;   // (tried again once the window is back)
        var folders = VideoProgramFolders();
        if (folders.Count == 0) { FetchVideoPrograms(); return; }   // (tried again every second: it starts once they're here)
        _streamRegion = region;
        _stream = new GameStream(Path.Combine(_dataFolder, "streaming"), folders, m => Post(() => Log(m)));
        _whep = new WhepClient(GameStream.WhepAddress);
        _remote.Whep = _whep.OfferAsync;
        // The video's sound is the game's own, taken where everything it plays is mixed (not the PC's: no other program's).
        _streamSound = new AudioEffectCapture { BufferLength = 0.5f };
        AudioServer.AddBusEffect(0, _streamSound);
        _stream.Start(region, DisplayServer.WindowGetNativeHandle(DisplayServer.HandleType.WindowHandle), _settings.RemoteVideo == RemoteVideo.P1080 ? 1080 : 720, 30, Turn,
                      (int)AudioServer.GetMixRate());
    }

    private void StopStream()
    {
        _remote?.SetVideo(null);
        _stream?.Dispose();
        _stream = null;
        if (_streamSound != null)
        {
            for (int i = AudioServer.GetBusEffectCount(0) - 1; i >= 0; i--)
                if (AudioServer.GetBusEffect(0, i) == _streamSound) AudioServer.RemoveBusEffect(0, i);
            _streamSound = null;
        }
        _whep?.Dispose();
        _whep = null;
    }

    /// <summary>Every frame: follows the window when it moves (checked once a second), and tells the pages whether there's video.</summary>
    private void ProcessStream(double delta)
    {
        var host = _remote;
        if (host == null) return;
        SendStreamSound();
        if ((_streamCheckIn -= delta) < 0)
        {
            _streamCheckIn = 1;
            if (_stream == null) StartStream();
            else if (WindowRegion() is { } region)
            {
                // Once it has stopped moving: the same place twice running.
                if (region == _streamRegion) _stream.MoveTo(region);
                _streamRegion = region;
            }
        }
        if (_stream is not { Live: true }) { host.SetVideo(null); return; }
        var ice = new List<RemoteIceServer> { new(GameStream.Stun) };
        if (Turn is { } turn) ice.Add(new RemoteIceServer(turn.Url, turn.User, turn.Password));
        host.SetVideo(ice);
    }

    /// <summary>Every frame: what the game has played since the last one, to the video (silence too, so the sound keeps time with the picture).</summary>
    private void SendStreamSound()
    {
        if (_stream == null || _streamSound is not { } sound) return;
        int frames = sound.GetFramesAvailable();
        if (frames <= 0) return;
        var samples = sound.GetBuffer(frames);
        byte[] pcm = new byte[samples.Length * 4];
        for (int i = 0; i < samples.Length; i++)
        {
            short left = (short)(Math.Clamp(samples[i].X, -1f, 1f) * short.MaxValue), right = (short)(Math.Clamp(samples[i].Y, -1f, 1f) * short.MaxValue);
            pcm[i * 4] = (byte)left;
            pcm[i * 4 + 1] = (byte)(left >> 8);
            pcm[i * 4 + 2] = (byte)right;
            pcm[i * 4 + 3] = (byte)(right >> 8);
        }
        _stream.WriteAudio(pcm);
    }

    private string VideoStatus =>
        _settings.RemoteVideo == RemoteVideo.Off ? "Video: off."
        : _videoDownload != null ? $"Video: getting the programs that send it ({VideoPrograms.Bytes / 1e6:0} MB, only this once): {_videoPercent}%."
        : _stream == null && _videoDownloadProblem is { } why ? $"Video: {why}"
        : _stream == null ? "Video: not started."
        : _stream.Problem is { } problem ? $"Video: {problem}"
        : _stream.Live ? $"Video: streaming{(_stream.Fps > 0 ? $" at {_stream.Fps:0} fps" : "")}."
        : "Video: starting…";

    private string _remoteMenuText = "\0";

    /// <summary>The Player List card's remote players: on or off, the address friends open, how it's going, and who is in.</summary>
    private void ShowRemoteInMenu()
    {
        string note = _remoteStatus, address = "";
        var rows = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (_remote != null && _remoteCode != null)
        {
            string who = _remotePlayers.Count == 0 ? "Nobody has joined yet."
                : string.Join(", ", _remotePlayers.Values.OrderBy(p => p.Seat.Peer).Select(p =>
                {
                    string state = !p.Seat.Present ? "away" : p.Live ? "monitor connected" : "no monitor yet";
                    bool playing = _settings.Golfers.Any(g => g.Name.Equals(p.GolferName, StringComparison.OrdinalIgnoreCase));
                    rows[p.GolferName] = $"From a browser  ·  {p.MonitorLabel}, {state}";
                    return $"{p.GolferName} ({p.MonitorLabel}, {state}{(playing ? "" : ", not in the player list")})";
                })) + ".";
            address = RemoteLinkText();
            note = $"{who}  {VideoStatus}{(_remoteStatus.Length > 0 ? $"  {_remoteStatus}" : "")}";
        }
        string text = $"{_remote != null}|{_settings.RemoteVideo}|{address}|{note}";
        if (text == _remoteMenuText) return;
        _remoteMenuText = text;
        _hud.MainMenu.SetRemote(_remote != null, address, note, _settings.RemoteVideo, rows);
    }

    // ---- players -------------------------------------------------------------------------------

    private RemotePlayer? PlayerOn(RemoteSeat seat) => _remotePlayers.Values.FirstOrDefault(p => p.Seat == seat);

    private bool HasRow(string name) => _settings.Golfers.Any(g => g.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// A page said hello. A browser the game knows is the player it was, on the row it had: back from a reload or a
    /// sleep, on a new connection after the relay restarted, or after the game itself did. Anyone else is a new
    /// player, added to the list and to a round being played.
    /// </summary>
    private void OnRemoteJoined(RemoteSeat seat)
    {
        var host = _remote!;
        string page = seat.PageId;
        string? name = null;
        if (_remotePlayers.TryGetValue(page, out var known))
        {
            if (known.Seat == seat)
            {
                if (seat.Name != known.Asked) known.Rename = known.Asked = seat.Name;   // (changed in the page's settings)
                else Log($"Remote: {known.GolferName} is back.");
                return;
            }
            // The same browser in a new seat (the relay restarted and numbered everyone afresh): a new session, over the new way to it.
            known.Stop.Cancel();
            _remotePlayers.Remove(page);
            name = known.GolferName;
        }
        else if (_settings.BrowserPlayers?.FirstOrDefault(b => b.Page == page) is { } before && RemoteFor(new Golfer(before.Name)) == null)
        {
            // From before the game restarted, or before remote players were switched off and on.
            name = before.Name;
        }
        else if (_remotePlayers.Values.FirstOrDefault(p => !p.Seat.Present && p.GolferName.Equals(seat.Name, StringComparison.OrdinalIgnoreCase)) is { } replaced)
        {
            // The same name as a remote player whose page has gone: the same person on another browser (the phone died).
            name = replaced.GolferName;
            replaced.Stop.Cancel();
            _remotePlayers.Remove(replaced.Seat.PageId);
            host.Remove(replaced.Seat.Peer, "You joined from another browser.");
        }
        if (name != null && !HasRow(name))
        {
            // Not in the list, but in the round being played (one carried on after the game restarted, which starts with only
            // the players at this PC in its list): back in the list, as they are in the round. Otherwise their row has been
            // taken off since, and they join afresh.
            var playing = _courseMode && _match is { RoundComplete: false } m
                ? m.Players.FirstOrDefault(g => g.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) : null;
            if (playing != null && _settings.Golfers.Count < Match.MaxPlayers)
            {
                EditMenuPlayers(_settings.Golfers.Append(playing).ToList());
                _hud.MainMenu.AddPlayerRow(playing);
            }
            else name = null;
        }
        bool back = name != null;
        if (name == null)
        {
            var golfers = _settings.Golfers;
            if (golfers.Count >= Match.MaxPlayers)
            {
                host.Remove(seat.Peer, $"The round is full ({Match.MaxPlayers} players).");
                _hud.Toast($"{seat.Name} couldn't join: the round is full", UiTheme.Warn);
                return;
            }
            // Never onto a row that's already someone: a second Sam is "Sam 2".
            name = seat.Name.Length > 16 ? seat.Name[..16].TrimEnd() : seat.Name;
            for (int n = 2; golfers.Any(g => g.Name.Equals(name, StringComparison.OrdinalIgnoreCase)); n++) name = $"{seat.Name} {n}";
            var added = golfers.Append(new Golfer(name, seat.LeftHanded)).ToList();
            _settings = _settings with { BrowserPlayers = WithBrowserPlayer(name, page) };   // (saved with the players, just below)
            bool inRound = _courseMode && _match is { RoundComplete: false } && _practice == null && _pin == null;
            if (inRound && _outcome == null)
                RegroupPlayers(added, Enumerable.Range(0, golfers.Count).Select(i => (int?)i).Append(null).ToList());
            else
            {
                EditMenuPlayers(added);
                _hud.MainMenu.AddPlayerRow(added[^1]);   // in New Round's player list, beside the players at this PC
                if (inRound) _hud.Toast($"{name} plays from the next round (or add them now: Menu > Add / Remove Players)", UiTheme.Ink);
            }
        }
        else SaveSettingsAlways(_settings with { BrowserPlayers = WithBrowserPlayer(name, page) });
        var p = new RemotePlayer(seat, name) { LeftHanded = seat.LeftHanded, Club = _hud.ClubCode };
        _remotePlayers[page] = p;
        _remoteWasUp = null;   // (if they're up, their monitor is given the club again)
        _hud.Toast(back ? $"{name} is back ({p.MonitorLabel})" : $"{name} joined from a browser ({p.MonitorLabel})", UiTheme.Accent);
        Log($"Remote: {name} {(back ? "is back, as the player they were" : "joined")} ({p.MonitorLabel}{(seat.LeftHanded ? ", left-handed" : "")}).");
        _ = Task.Run(() => DriveRemoteAsync(p));
    }

    /// <summary>
    /// A remote player changed their name on their page: their row takes it, in the player list and in a round being
    /// played (where it waits until nothing is moving). A row the host has renamed or removed since is left alone.
    /// </summary>
    private void TryRename(RemotePlayer p)
    {
        string old = p.GolferName, asked = p.Rename ?? "";
        var golfers = _settings.Golfers;
        int row = golfers.ToList().FindIndex(g => g.Name.Equals(old, StringComparison.OrdinalIgnoreCase));
        string name = asked.Length > 16 ? asked[..16].TrimEnd() : asked;
        if (row < 0 || name.Length == 0 || name == golfers[row].Name) { p.Rename = null; return; }
        var match = _courseMode && _match is { RoundComplete: false } m && m.Players.Any(g => g.Name.Equals(old, StringComparison.OrdinalIgnoreCase)) ? _match : null;
        if (match != null && (_loading || _practice != null || _pin != null || _outcome != null || _player.IsPlaying || _camera.Flying)) return;   // later
        p.Rename = null;
        // Never onto a name that's already someone else's: a second Sam is "Sam 2".
        for (int n = 2; golfers.Where((_, i) => i != row).Any(g => g.Name.Equals(name, StringComparison.OrdinalIgnoreCase)); n++) name = $"{asked} {n}";
        var renamed = golfers.Select((g, i) => i == row ? g with { Name = name } : g).ToList();
        p.GolferName = name;
        _settings = _settings with { BrowserPlayers = WithBrowserPlayer(name, p.Seat.PageId) };   // (saved with the players, just below)
        if (match != null)
        {
            var was = match.Players.ToList();
            RegroupPlayers(renamed, golfers.Select(g => was.FindIndex(w => w.Name.Equals(g.Name, StringComparison.OrdinalIgnoreCase)) is var i and >= 0 ? (int?)i : null).ToList());
        }
        else EditMenuPlayers(renamed);
        _hud.MainMenu.RenamePlayerRow(old, name);
        _remoteWasUp = null;
        _hud.Toast($"{old} is now {name}", UiTheme.Accent);
        Log($"Remote: {old} changed their name to {name}.");
    }

    /// <summary>
    /// The browsers remembered, with this one playing this row: so the row isn't a player at this PC the next time the
    /// game starts, and the browser gets it back if it's still there. (The last dozen: a row or a browser has one entry.)
    /// </summary>
    private IReadOnlyList<BrowserPlayer> WithBrowserPlayer(string name, string page) =>
        (_settings.BrowserPlayers ?? Array.Empty<BrowserPlayer>())
            .Where(b => b.Page != page && !b.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            .Append(new BrowserPlayer(name, page)).TakeLast(12).ToList();

    /// <summary>How long a lobby is one to come back to: as long as the relay keeps one.</summary>
    private static readonly TimeSpan BrowserLobbyLife = TimeSpan.FromHours(12);
    private string? _remoteToken;
    private DateTime _remoteOpened;

    /// <summary>
    /// A round is being carried on from before: if friends on web pages were in it and their lobby is still one to
    /// come back to (the game stopped with remote players on), it's opened again, and they get their rows back as
    /// their pages find it.
    /// </summary>
    private void ResumeRemoteFor(IEnumerable<string> players)
    {
        if (_remote != null || _online != null) return;
        if (_settings.BrowserLobby is not { } lobby || DateTime.UtcNow - lobby.Opened >= BrowserLobbyLife) return;
        if (_settings.BrowserPlayers is not { Count: > 0 } browsers) return;
        if (!players.Any(n => browsers.Any(b => b.Name.Equals(n, StringComparison.OrdinalIgnoreCase)))) return;
        Log("Remote players: this round had players on web pages; opening their lobby again.");
        Post(StartRemote);
    }

    /// <summary>One session after another for a remote player's monitor, as this PC's own reconnects when it drops.</summary>
    private async Task DriveRemoteAsync(RemotePlayer p)
    {
        string name = p.GolferName;
        void SessionLog(string m) => Post(() => Log($"{name}: {m}"));
        while (!p.Stop.IsCancellationRequested)
        {
            ILaunchMonitorSession s;
            try
            {
                if (p.Seat.Monitor == "r10")
                {
                    var capture = new MonitorCapture(_dataFolder, "r10-remote");
                    s = new R10Session(() => new RemoteR10Link(p.Seat.Tunnel, SessionLog), SessionLog, capture.Write);
                }
                else s = MonitorLinks.NewRemoteSquareSession(p.Seat.Tunnel, SessionLog);
            }
            catch (NotSupportedException ex) { SessionLog(ex.Message); return; }
            p.Session = s;
            s.Connected += info => Post(() =>
            {
                p.Live = true;
                p.Ready = false;
                p.NotReady = s is IBallSensingMonitor ? "Place a ball" : "Not ready";
                _hud.Toast($"{name}'s monitor connected", UiTheme.Accent);
                Log($"{name}: connected to {info.Description}");
                if (RemoteUp == p) SendClubToMonitor();
            });
            if (s is IBallSensingMonitor sensing)
                sensing.Sensor += sn => Post(() =>
                {
                    p.Ready = sn.BallReady;
                    p.NotReady = sn.BallDetected ? "Ball not ready" : "Place a ball";
                });
            s.ReadinessChanged += r => Post(() =>
            {
                p.Ready = r.Ready;
                p.NotReady = r.Text;
            });
            s.Shot += ms => Post(() => OnRemoteShot(p, s, ms));
            s.Ended += reason => Post(() =>
            {
                if (p.Live) Log($"{name}: monitor session ended ({reason})");
                p.Live = p.Ready = false;
            });
            using (p.Stop.Token.Register(s.Stop))
            {
                try { await s.RunAsync(p.Club, p.LeftHanded); }
                catch (Exception ex) when (ex is not OperationCanceledException) { SessionLog($"Monitor session failed: {ex.Message}"); }
            }
            try { await Task.Delay(3000, p.Stop.Token); } catch (OperationCanceledException) { }
        }
    }

    // ---- the turn ------------------------------------------------------------------------------

    /// <summary>A shot from a remote player's monitor: played only on their turn (otherwise their page is told whose it is).</summary>
    private void OnRemoteShot(RemotePlayer p, ILaunchMonitorSession s, MonitorShot ms)
    {
        if (_remote == null || !_remotePlayers.ContainsValue(p)) return;
        p.Ready = false;   // it's just been hit
        bool counts = RemoteUp == p && _remote.TakesShot(p.Seat.Peer);
        if (!counts)
        {
            if (RemoteUp == p) return;            // (their turn, but the pages haven't been told yet: TakesShot has said why)
            _remote.TakesShot(p.Seat.Peer);       // tells their page, and raises Refused
            return;
        }
        OnMonitorShot(s, ms);
    }

    /// <summary>
    /// A shot from this PC's monitor (or its GSPro connector) while a remote player is up doesn't count: true, with a
    /// word on screen, when that's so.
    /// </summary>
    private bool RemoteTurnBlocksLocalShot()
    {
        if (RemoteUp is not { } p) return false;
        _hud.Toast($"It's {p.GolferName}'s turn (they hit on their own monitor)", UiTheme.Ink);
        Log($"A shot from this PC's monitor wasn't counted: it's {p.GolferName}'s turn.");
        return true;
    }

    /// <summary>A button on the page of the player who is up: one of the game's own commands.</summary>
    private void OnRemotePressed(RemoteSeat seat, string command)
    {
        if (RemoteUp?.Seat != seat || !Enum.TryParse<Command>(command, out var c)) return;
        // As for the keyboard: nothing while a menu or the settings have the screen (the scorecard can be closed again).
        if (_loading || _hud.SettingsOpen || _hud.ModalOpen) return;
        Do(c);
    }

    /// <summary>
    /// Every frame: tells the pages whose turn it is, and when the turn passes between this PC and a remote player
    /// (or from one remote player to another) gives the monitor now in front the club and hand on screen.
    /// </summary>
    private void ProcessRemote(double delta)
    {
        var host = _remote;
        if (host == null) return;
        ProcessStream(delta);
        foreach (var renaming in _remotePlayers.Values.Where(p => p.Rename != null).ToList()) TryRename(renaming);
        var golfer = PlayerUp;
        var up = RemoteFor(golfer);
        if (up != _remoteWasUp)
        {
            _remoteWasUp = up;
            if (up == null) { _hud.SetMonitorLive(_monitorLive); SendPlayerToConnector(); }
            SendClubToMonitor();
        }
        if (up != null) _hud.SetMonitorLive(true);   // their shots only ever come from a monitor

        if (golfer == null) host.SetTurn(null);
        else
        {
            var round = _courseMode ? _round : null;
            bool ready = _outcome == null && !_player.IsPlaying && !_camera.Flying && round is not { Holed: true }
                         && !_hud.ModalOpen && !_hud.SettingsOpen;
            host.SetTurn(new RemoteTurn(up?.Seat.Peer ?? 0, golfer.Name, _hud.Club.Label, _courseMode && _match != null ? _match.Hole.Number : 0,
                                        round?.Strokes ?? 0, ready));
        }
        if (_online == null && !_hud.MainMenu.IsOpen)
            _hud.SetOnlineLine(up == null ? null : up.Live && up.Seat.Present ? $"{up.GolferName} is playing from a browser" : up.Waiting,
                               up is { } u && !(u.Live && u.Seat.Present));
        ShowRemoteInMenu();
    }

    /// <summary>The Ready light while a remote player is up: their monitor's word, not this PC's.</summary>
    private bool RemoteReady()
    {
        if (RemoteUp is not { } p) return false;
        bool ready = p.Seat.Present && p.Live && p.Ready;
        _hud.Shot.SetReady(ready, ready ? "Ready" : p.Waiting);
        return true;
    }
}
