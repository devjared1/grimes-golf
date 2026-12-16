using GrimesGolf.Online.Transport;

namespace GrimesGolf.Online.Remote;

/// <summary>A player on a browser page: who they said they are, and the way to their monitor.</summary>
public sealed class RemoteSeat
{
    internal RemoteSeat(int peer, GattTunnel tunnel)
    {
        Peer = peer;
        Tunnel = tunnel;
    }

    /// <summary>
    /// The relay's number for the page. A page that drops and comes back (same browser) keeps it, unless the relay
    /// itself restarted: then every page is numbered afresh, and <see cref="PageId"/> is what says who is who.
    /// </summary>
    public int Peer { get; }
    /// <summary>The browser's own name for itself (<see cref="RemoteMessage.Page"/>): the same for as long as it keeps its storage.</summary>
    public string PageId { get; internal set; } = "";
    public GattTunnel Tunnel { get; }
    public string Name { get; internal set; } = "Player";
    public bool LeftHanded { get; internal set; }
    /// <summary>"square" or "r10".</summary>
    public string Monitor { get; internal set; } = "square";
    /// <summary>The page is in the lobby now (false while its phone sleeps or its connection is down).</summary>
    public bool Present { get; internal set; }
    internal bool Seated;
}

/// <summary>Whose turn it is, as the pages are told.</summary>
/// <param name="UpPeer">The seat that is up; 0 when it's someone at the host's own PC.</param>
/// <param name="Up">Their name.</param>
/// <param name="Strokes">The strokes they have taken on this hole.</param>
/// <param name="Ready">The game is waiting for their shot.</param>
public sealed record RemoteTurn(int UpPeer, string Up, string? Club, int Hole, int Strokes, bool Ready);

/// <summary>
/// The game's end of browser play (docs/browser-play-plan.md): a seat for each page in the lobby, with the tunnel to
/// its monitor; whose turn it is, told to every page; and the gate that only lets the player who is up hit a shot or
/// press a button.
/// <para>Events are raised on the relay's thread.</para>
/// </summary>
public sealed class RemoteHost : IDisposable
{
    public const int MaxNameLength = 20;

    private readonly ILobbyLink _link;
    private readonly Action<string> _log;
    private readonly object _gate = new();
    private readonly Dictionary<int, RemoteSeat> _seats = new();
    private RemoteTurn? _turn;
    private IReadOnlyList<RemoteIceServer>? _video;
    private int _offers;

    /// <summary>The longest a WebRTC offer may be: a real one is a few thousand characters.</summary>
    public const int MaxSdpLength = 32 * 1024;
    /// <summary>The most offers being answered at once (a page asks again only when its video has dropped).</summary>
    public const int MaxOffersAtOnce = 8;

    /// <summary>
    /// Answers a page's WebRTC offer for the video of the game (the WHEP exchange with the video server on this PC):
    /// the answer's session description, or an exception saying why not. Set once, before any page joins.
    /// </summary>
    public Func<string, CancellationToken, Task<string>>? Whep { get; set; }

    /// <summary>A page has said hello, the first time or on coming back (its name, hand and monitor may have changed).</summary>
    public event Action<RemoteSeat>? PageJoined;
    /// <summary>A page has gone from the lobby. Its seat stays, for when it comes back.</summary>
    public event Action<RemoteSeat>? PageLeft;
    /// <summary>A button from the player who is up: one of <see cref="RemoteCommands.Allowed"/>.</summary>
    public event Action<RemoteSeat, string>? Pressed;
    /// <summary>A shot was turned away (<see cref="TakesShot"/>), with what its page was told.</summary>
    public event Action<RemoteSeat, string>? Refused;

    public RemoteHost(ILobbyLink link, Action<string> log)
    {
        _link = link;
        _log = log;
        _link.Event += OnEvent;
    }

    /// <summary>The players who have said hello, in the order they joined the lobby.</summary>
    public IReadOnlyList<RemoteSeat> Seats
    {
        get { lock (_gate) return _seats.Values.Where(s => s.Seated).OrderBy(s => s.Peer).ToList(); }
    }

    /// <summary>
    /// Says whose turn it is (null: no round is being played). Every page is told, and one that arrives later is told
    /// then. Call it again whenever any part changes.
    /// </summary>
    public void SetTurn(RemoteTurn? turn)
    {
        lock (_gate)
        {
            if (turn == _turn) return;
            _turn = turn;
            foreach (var seat in _seats.Values)
                if (seat.Seated && seat.Present) SendTurn(seat);
        }
    }

    /// <summary>
    /// Says whether there is video of the game to watch, and the STUN and TURN servers a page should use to reach it
    /// (null: no video). Every page is told, and one that arrives later is told then.
    /// </summary>
    public void SetVideo(IReadOnlyList<RemoteIceServer>? iceServers)
    {
        lock (_gate)
        {
            if (iceServers == null ? _video == null : _video != null && iceServers.SequenceEqual(_video)) return;
            _video = iceServers;
            foreach (var seat in _seats.Values)
                if (seat.Seated && seat.Present) SendVideo(seat);
        }
    }

    private void SendVideo(RemoteSeat seat) =>
        _link.Send((_video is { } ice ? new RemoteMessage(RemoteMessage.Video) { On = true, Ice = ice } : new RemoteMessage(RemoteMessage.Video)).ToJson(), seat.Peer);

    /// <summary>A page's offer for the video: passed to <see cref="Whep"/>, and its answer (or why not) sent back.</summary>
    private void OnWhep(RemoteSeat seat, RemoteMessage offer)
    {
        void Reply(string? sdp, string? error) =>
            _link.Send(new RemoteMessage(RemoteMessage.Whep) { Id = offer.Id, Sdp = sdp, Error = error }.ToJson(), seat.Peer);
        Func<string, CancellationToken, Task<string>>? whep;
        lock (_gate)
        {
            whep = seat.Seated && _video != null ? Whep : null;
            if (whep != null && _offers >= MaxOffersAtOnce) whep = null;
            if (whep != null) _offers++;
        }
        if (offer.Sdp is not { Length: > 0 and <= MaxSdpLength } sdp || whep == null)
        {
            if (whep != null) lock (_gate) _offers--;
            Reply(null, "There is no video right now.");
            return;
        }
        _ = Task.Run(async () =>
        {
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                Reply(await whep(sdp, timeout.Token), null);
            }
            catch (Exception e)
            {
                _log($"[page {seat.Peer}] The video couldn't be started: {e.Message}");
                Reply(null, "The video couldn't be started.");
            }
            finally { lock (_gate) _offers--; }
        });
    }

    /// <summary>
    /// Whether a shot from this seat's monitor counts: only when the seat is up. Otherwise its page is told why
    /// (someone practising between turns would play into another player's turn) and <see cref="Refused"/> is raised.
    /// </summary>
    public bool TakesShot(int peer)
    {
        RemoteSeat? seat;
        string why;
        lock (_gate)
        {
            if (_turn?.UpPeer == peer) return true;
            if (!_seats.TryGetValue(peer, out seat)) return false;
            why = WhyNot();
            Say(seat, why);
        }
        Refused?.Invoke(seat, why);
        return false;
    }

    /// <summary>Takes a player out: their monitor is let go and their page is told why. (The same browser can join again.)</summary>
    public void Remove(int peer, string why = "The host took you out of the round.")
    {
        RemoteSeat? seat;
        lock (_gate)
        {
            if (!_seats.Remove(peer, out seat)) return;
            Say(seat, why);
        }
        seat.Tunnel.PageLeft();
    }

    /// <summary>A line for one player's page.</summary>
    public void Say(int peer, string text)
    {
        lock (_gate)
            if (_seats.TryGetValue(peer, out var seat)) Say(seat, text);
    }

    private string WhyNot() => _turn is { } t ? $"It's {t.Up}'s turn." : "No round is being played yet.";

    private void Say(RemoteSeat seat, string text) => _link.Send(new RemoteMessage(RemoteMessage.Say) { Text = text }.ToJson(), seat.Peer);

    private void SendTurn(RemoteSeat seat)
    {
        var m = _turn is { } t
            ? new RemoteMessage(RemoteMessage.Turn) { Up = t.Up, Yours = t.UpPeer == seat.Peer, Club = t.Club, Hole = t.Hole, Strokes = t.Strokes, Ready = t.Ready }
            : new RemoteMessage(RemoteMessage.Turn);
        _link.Send(m.ToJson(), seat.Peer);
    }

    private void OnEvent(LinkEvent e)
    {
        switch (e)
        {
            case LinkEvent.Message m when m.From > 0:
                if (RemoteMessage.Parse(m.Data) is not { } message) { _log($"[page {m.From}] A message from the page wasn't understood"); break; }
                var seat = Seat(m.From);
                if (message.Type == RemoteMessage.Press) { OnPress(seat, message.Command); break; }
                if (message.Type == RemoteMessage.Whep) { OnWhep(seat, message); break; }
                if (message.Type == RemoteMessage.Hello) seat = SeatFor(seat, PageIdOf(message.Page, m.From));
                seat.Tunnel.Receive(message);
                if (message.Type != RemoteMessage.Hello) break;
                lock (_gate)
                {
                    seat.Name = Clean(message.Name);
                    seat.LeftHanded = message.LeftHanded;
                    seat.Monitor = message.Monitor == "r10" ? "r10" : "square";
                    seat.Present = seat.Seated = true;
                    SendTurn(seat);
                    SendVideo(seat);
                }
                PageJoined?.Invoke(seat);
                break;
            case LinkEvent.PeerLeft p:
                RemoteSeat? gone;
                lock (_gate)
                {
                    if (!_seats.TryGetValue(p.Peer, out gone)) break;
                    gone.Present = false;
                }
                gone.Tunnel.PageLeft();
                if (gone.Seated) PageLeft?.Invoke(gone);
                break;
            case LinkEvent.Lost:
                // This PC's own connection dropped: nothing from any page gets through until it's back, and each page
                // says hello again when it is.
                List<RemoteSeat> all;
                lock (_gate)
                {
                    all = _seats.Values.ToList();
                    foreach (var s in all) s.Present = false;
                }
                foreach (var s in all) s.Tunnel.PageLeft();
                break;
        }
    }

    private void OnPress(RemoteSeat seat, string? command)
    {
        if (command == null || !RemoteCommands.Allowed.Contains(command))
        {
            _log($"[page {seat.Peer}] A button the page may not press was dropped: {command}");
            return;
        }
        lock (_gate)
        {
            if (!seat.Seated) return;
            if (_turn?.UpPeer != seat.Peer) { Say(seat, WhyNot()); return; }
        }
        Pressed?.Invoke(seat, command);
    }

    /// <summary>
    /// The seat for a hello from this browser on this peer number. After the relay restarts it numbers the pages as
    /// they come back, so a number can now be another browser's: that browser gets a seat of its own (the one who had
    /// the number has left it), and a seat the browser had under another number is given up.
    /// </summary>
    private RemoteSeat SeatFor(RemoteSeat seat, string pageId)
    {
        var left = new List<RemoteSeat>();
        lock (_gate)
        {
            foreach (var other in _seats.Values.Where(s => s != seat && s.PageId == pageId).ToList())
            {
                _seats.Remove(other.Peer);
                other.Present = false;
                left.Add(other);
            }
            if (seat.Seated && seat.PageId != pageId)
            {
                seat.Present = false;
                left.Add(seat);
                var tunnel = new GattTunnel(data => _link.Send(data, seat.Peer), text => _log($"[page {seat.Peer}] {text}"));
                seat = _seats[seat.Peer] = new RemoteSeat(seat.Peer, tunnel);
            }
            seat.PageId = pageId;
        }
        foreach (var gone in left)
        {
            gone.Tunnel.PageLeft();
            if (gone.Seated) PageLeft?.Invoke(gone);
        }
        return seat;
    }

    /// <summary>A page's name for itself as it can be trusted: letters and digits, not long. A page that gives none is known by its number.</summary>
    private static string PageIdOf(string? page, int peer) =>
        page is { Length: >= 8 and <= 64 } && page.All(char.IsAsciiLetterOrDigit) ? page.ToLowerInvariant() : $"peer{peer}";

    private RemoteSeat Seat(int peer)
    {
        lock (_gate)
        {
            if (_seats.TryGetValue(peer, out var seat)) return seat;
            var tunnel = new GattTunnel(data => _link.Send(data, peer), text => _log($"[page {peer}] {text}"));
            return _seats[peer] = new RemoteSeat(peer, tunnel);
        }
    }

    /// <summary>A name as it can be shown: no control characters, and not long.</summary>
    private static string Clean(string? name)
    {
        string kept = new string((name ?? "").Where(c => !char.IsControl(c) && !char.IsSurrogate(c)).ToArray()).Trim();
        if (kept.Length > MaxNameLength) kept = kept[..MaxNameLength].TrimEnd();
        return kept.Length == 0 ? "Player" : kept;
    }

    public void Dispose() => _link.Event -= OnEvent;
}
