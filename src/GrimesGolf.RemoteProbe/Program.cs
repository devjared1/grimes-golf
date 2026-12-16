using GrimesGolf.Bluetooth;
using GrimesGolf.Core.Garmin;
using GrimesGolf.Core.Monitors;
using GrimesGolf.Online.Remote;
using GrimesGolf.Online.Transport;

// Hosts a lobby on the relay and, for each browser page that joins it, runs the monitor session the game would,
// over that page's Bluetooth. With more than one page, they take turns: a shot counts only from the player who is up.
// See docs/browser-play-plan.md (S1).
//
//   dotnet run --project src/GrimesGolf.Relay --urls http://localhost:5080
//   dotnet run --project src/GrimesGolf.RemoteProbe -- --lag 300
//
// Options: --relay <ws url>  (default ws://localhost:5080/ws)
//          --lag <ms>        added to each round trip, half each way (default 0)
//          --club <code>     the club the Square is told (default I7)
string relay = "ws://localhost:5080/ws", club = "I7";
int lagMs = 0;
for (int i = 0; i < args.Length; i++)
{
    string? Next() => i + 1 < args.Length ? args[++i] : null;
    switch (args[i])
    {
        case "--relay": relay = Next() ?? relay; break;
        case "--club": club = Next() ?? club; break;
        case "--lag" when int.TryParse(Next(), out int ms): lagMs = ms; break;
        default: Console.Error.WriteLine($"Unknown option {args[i]}"); return 1;
    }
}

var gate = new object();
void Log(string text) { lock (gate) Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {text}"); }

using var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };

var relayUri = new Uri(relay);
var client = new RelayClient(RelayClient.WebSocketTo(relayUri), RelayRole.Host, null, Guid.NewGuid().ToString("N"));
ILobbyLink link = lagMs > 0 ? new DelayedLink(client, TimeSpan.FromMilliseconds(lagMs / 2.0)) : client;
using var host = new RemoteHost(link, Log);
var driving = new HashSet<int>();
int up = 0, strokes = 0;

link.Event += e =>
{
    switch (e)
    {
        case LinkEvent.Opened o:
            string page = new UriBuilder(relayUri) { Scheme = relayUri.Scheme == "wss" ? "https" : "http", Path = "/play/", Fragment = o.Code }.Uri.ToString();
            Log($"Lobby {o.Code}{(o.Resumed ? " (back)" : "")}. Open in Chrome: {page}");
            break;
        case LinkEvent.Lost l: Log($"Relay connection lost: {l.Reason}"); break;
        case LinkEvent.Closed c: Log($"Relay: {c.Reason}"); stop.Cancel(); break;
        case LinkEvent.PeerJoined p: Log($"[page {p.Peer}] in the lobby"); break;
        case LinkEvent.PeerLeft p: Log($"[page {p.Peer}] left"); break;
    }
};
host.PageJoined += seat =>
{
    Log($"[page {seat.Peer}] {seat.Name}, {seat.Monitor}{(seat.LeftHanded ? ", left-handed" : "")}");
    lock (driving) if (!driving.Add(seat.Peer)) return;
    _ = Task.Run(() => DriveAsync(seat));
    PassTurn();
};
host.Pressed += (seat, command) => Log($"[page {seat.Peer}] PRESSED {command}");
host.Refused += (seat, why) => Log($"[page {seat.Peer}] shot refused: {why}");

Log($"Connecting to {relay}{(lagMs > 0 ? $", {lagMs} ms of lag added" : "")}. Ctrl+C to stop.");
client.Start();
try { await Task.Delay(Timeout.Infinite, stop.Token); } catch (OperationCanceledException) { }
link.Dispose();
return 0;

// A stand-in for a round: the turn goes to the first player at the start and to the next after each shot that counts.
void PassTurn(RemoteSeat? after = null)
{
    lock (driving)
    {
        var seats = host.Seats;
        if (seats.Count == 0) return;
        if (after != null) { strokes++; up = seats[(seats.ToList().FindIndex(s => s.Peer == after.Peer) + 1) % seats.Count].Peer; }
        else if (seats.All(s => s.Peer != up)) up = seats[0].Peer;
        var player = seats.First(s => s.Peer == up);
        host.SetTurn(new RemoteTurn(up, player.Name, club, 1, strokes, Ready: true));
    }
}

// One session after another for a page's monitor, as the game does when a monitor drops and comes back.
async Task DriveAsync(RemoteSeat seat)
{
    int peer = seat.Peer;
    var tunnel = seat.Tunnel;
    void L(string text) => Log($"[page {peer}] {text}");
    while (!stop.IsCancellationRequested)
    {
        var hello = tunnel.Hello!;
        ILaunchMonitorSession session = hello.Monitor == "r10"
            ? new R10Session(() => new RemoteR10Link(tunnel, L), L, raw => L($"   {raw}"))
            : new SquareMonitorAdapter(() => new RemoteSquareLink(tunnel), L, RemoteSquareLink.ClubWait);
        session.Connected += info => L($"CONNECTED: {info.Description}; {string.Join(", ", info.Stats.Select(s => $"{s.Label} {s.Value}"))}");
        session.Battery += b => L($"Battery {b.Level}% {b.Charging}");
        session.ReadinessChanged += r => L($"{(r.Ready ? "READY" : "not ready")}: {r.Text}");
        session.Shot += shot =>
        {
            if (!host.TakesShot(peer)) return;
            L($"SHOT: {shot.Input}{(shot.Notes is { Count: > 0 } n ? $" ({string.Join("; ", n)})" : "")}");
            PassTurn(seat);
        };
        session.Ended += reason => L($"SESSION ENDED: {reason}");
        L("Waiting for the monitor (tap Connect monitor on the page)");
        using (stop.Token.Register(session.Stop)) await session.RunAsync(club, hello.LeftHanded);
        try { await Task.Delay(3000, stop.Token); } catch (OperationCanceledException) { }
    }
}
