using System.Collections.Concurrent;
using System.Net.WebSockets;
using Microsoft.AspNetCore.Mvc.Testing;
using GrimesGolf.Core.Square;
using GrimesGolf.Online.Remote;
using GrimesGolf.Online.Transport;
using Xunit;

namespace GrimesGolf.Online.Tests;

/// <summary>
/// Browser players as seats in a round: who is in the lobby, whose turn it is, and what a page may do out of turn.
/// The real relay in-process, with <see cref="FakePage"/>s for the browsers.
/// </summary>
public sealed class RemoteSeatTests : IDisposable
{
    private static readonly RelayClientOptions Fast = new()
    {
        FirstRetry = TimeSpan.FromMilliseconds(50), MaxRetry = TimeSpan.FromMilliseconds(200),
        PingEvery = TimeSpan.FromMilliseconds(200), DeadAfter = TimeSpan.FromSeconds(3),
    };

    private readonly WebApplicationFactory<Program> _relay = new();
    private readonly List<IDisposable> _cleanup = new();
    private readonly ConcurrentQueue<string> _log = new();
    private readonly ConcurrentQueue<(int Peer, string Command)> _pressed = new();
    private readonly ConcurrentQueue<(int Peer, string Why)> _refused = new();
    private RemoteHost _host = null!;
    private string _code = "";

    private Func<CancellationToken, Task<WebSocket>> Connect => ct => _relay.Server.CreateWebSocketClient().ConnectAsync(new Uri("ws://localhost/ws"), ct);

    private static void Soon(Func<bool> what, string because = "") =>
        Assert.True(SpinWait.SpinUntil(what, TimeSpan.FromSeconds(10)), because);

    private async Task Host()
    {
        var link = new RelayClient(Connect, RelayRole.Host, null, Guid.NewGuid().ToString("N"), Fast);
        var opened = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        link.Event += e => { if (e is LinkEvent.Opened o) opened.TrySetResult(o.Code); };
        _host = new RemoteHost(link, _log.Enqueue);
        _host.Pressed += (seat, command) => _pressed.Enqueue((seat.Peer, command));
        _host.Refused += (seat, why) => _refused.Enqueue((seat.Peer, why));
        _cleanup.Add(_host);
        _cleanup.Add(link);
        link.Start();
        _code = await opened.Task.WaitAsync(TimeSpan.FromSeconds(30));
    }

    /// <summary>A browser joins and says hello; its seat once the game has it.</summary>
    private (FakePage Page, RemoteSeat Seat) Join(string name, string monitor = "square")
    {
        int before = _host.Seats.Count;
        var link = new RelayClient(Connect, RelayRole.Join, _code, Guid.NewGuid().ToString("N"), Fast);
        var page = new FakePage(link, new FakeSquareGatt(), monitor, name);
        _cleanup.Add(page);
        link.Start();
        Soon(() => _host.Seats.Count > before, "The page never got a seat");
        return (page, _host.Seats[^1]);
    }

    [Fact]
    public async Task EveryPageHasASeatAndIsToldWhoseTurnItIs()
    {
        await Host();
        var (samPage, sam) = Join("Sam");
        var (alexPage, alex) = Join("  Alex\u0007 with a name much too long to show  ", "r10");
        Assert.Equal(("Sam", "square", true), (sam.Name, sam.Monitor, sam.Present));
        Assert.Equal(("Alex with a name muc", "r10"), (alex.Name, alex.Monitor));

        // Before a round, a page is told there isn't one.
        Soon(() => samPage.Turn != null);
        Assert.Null(samPage.Turn!.Up);

        _host.SetTurn(new RemoteTurn(sam.Peer, "Sam", "7 Iron", 3, 1, Ready: true));
        Soon(() => samPage.Turn?.Up == "Sam" && alexPage.Turn?.Up == "Sam");
        Assert.Equal((true, "7 Iron", 3, 1, true), (samPage.Turn!.Yours, samPage.Turn.Club, samPage.Turn.Hole, samPage.Turn.Strokes, samPage.Turn.Ready));
        Assert.False(alexPage.Turn!.Yours);

        // The host's own player is up: nobody's page says "yours".
        _host.SetTurn(new RemoteTurn(0, "Jared", "Driver", 4, 0, Ready: false));
        Soon(() => samPage.Turn?.Up == "Jared" && alexPage.Turn?.Up == "Jared");
        Assert.False(samPage.Turn!.Yours || alexPage.Turn!.Yours);

        // Someone who joins mid-round is told straight away.
        var (latePage, _) = Join("Lee");
        Soon(() => latePage.Turn?.Up == "Jared");
    }

    [Fact]
    public async Task OnlyThePlayerWhoIsUpMayPressAButtonAndOnlyTheHarmlessOnes()
    {
        await Host();
        var (samPage, sam) = Join("Sam");
        var (alexPage, alex) = Join("Alex");
        _host.SetTurn(new RemoteTurn(sam.Peer, "Sam", "7 Iron", 1, 0, Ready: true));
        Soon(() => alexPage.Turn?.Up == "Sam");

        alexPage.Press("AimLeft");
        Soon(() => alexPage.Said.Contains("It's Sam's turn."));
        samPage.Press("AimLeft");
        samPage.Press("Tuner");      // would break the round for everyone
        samPage.Press("RestartHole");
        samPage.Press("Mulligan");
        Soon(() => _pressed.Count == 2);
        Assert.Equal(new[] { (sam.Peer, "AimLeft"), (sam.Peer, "Mulligan") }, _pressed);
        Assert.Empty(samPage.Said);
        Assert.Equal(2, _log.Count(l => l.Contains("may not press")));
        Assert.DoesNotContain(_pressed, p => p.Peer == alex.Peer);
    }

    [Fact]
    public async Task AShotCountsOnlyFromThePlayerWhoIsUp()
    {
        await Host();
        var (samPage, sam) = Join("Sam");
        var (alexPage, alex) = Join("Alex");

        Assert.False(_host.TakesShot(sam.Peer));   // no round yet
        Soon(() => samPage.Said.Contains("No round is being played yet."));

        _host.SetTurn(new RemoteTurn(alex.Peer, "Alex", "Driver", 1, 0, Ready: true));
        Assert.True(_host.TakesShot(alex.Peer));
        Assert.False(_host.TakesShot(sam.Peer));
        Soon(() => samPage.Said.Contains("It's Alex's turn."));
        Assert.Equal(new[] { (sam.Peer, "No round is being played yet."), (sam.Peer, "It's Alex's turn.") }, _refused);
        Assert.Empty(alexPage.Said);
        Assert.False(_host.TakesShot(99));   // nobody's monitor
    }

    [Fact]
    public async Task ASeatOutlastsItsPageAndTheHostCanTakeAPlayerOut()
    {
        await Host();
        var (samPage, sam) = Join("Sam");
        var (alexPage, alex) = Join("Alex");
        var left = new ConcurrentQueue<int>();
        _host.PageLeft += seat => left.Enqueue(seat.Peer);

        samPage.Dispose();   // the phone went to sleep
        Soon(() => left.Contains(sam.Peer));
        Assert.False(sam.Present);
        Assert.Equal(new[] { sam.Peer, alex.Peer }, _host.Seats.Select(s => s.Peer));

        _host.Remove(alex.Peer);
        Soon(() => alexPage.Said.Contains("The host took you out of the round."));
        Assert.Equal(new[] { sam.Peer }, _host.Seats.Select(s => s.Peer));
    }

    // ---- drops ----

    /// <summary>The game's end of a lobby with no relay: what the relay would say is said by the test.</summary>
    private sealed class BareLink : ILobbyLink
    {
        public event Action<LinkEvent>? Event;
        public string? Code => "TESTS";
        public int? Peer => 0;
        public void Send(string data, int? to = null) { }
        public void Dispose() { }
        public void Hello(int peer, string name, string page) =>
            Event?.Invoke(new LinkEvent.Message(peer, new RemoteMessage(RemoteMessage.Hello) { Name = name, Page = page, Monitor = "square" }.ToJson()));
        public void Lose() => Event?.Invoke(new LinkEvent.Lost("The relay restarted"));
    }

    [Fact]
    public void AfterTheRelayRestartsEachBrowserIsStillItselfWhateverNumberItIsGiven()
    {
        var link = new BareLink();
        using var host = new RemoteHost(link, _log.Enqueue);
        var left = new List<RemoteSeat>();
        var joined = new List<RemoteSeat>();
        host.PageLeft += left.Add;
        host.PageJoined += joined.Add;
        link.Hello(1, "Sam", "aaaaaaaaaaaaaaaa");
        link.Hello(2, "Alex", "bbbbbbbbbbbbbbbb");
        var (sam, alex) = (host.Seats[0], host.Seats[1]);
        Assert.Equal(("aaaaaaaaaaaaaaaa", "bbbbbbbbbbbbbbbb"), (sam.PageId, alex.PageId));

        // A reload, or a phone waking: the same browser under the same number is the same seat.
        link.Hello(1, "Sam", "aaaaaaaaaaaaaaaa");
        Assert.Same(sam, host.Seats[0]);
        Assert.Empty(left);

        // The relay restarts and numbers the pages as they come back: Alex's is first this time.
        link.Lose();
        Assert.False(sam.Present || alex.Present);
        joined.Clear();
        link.Hello(1, "Alex", "bbbbbbbbbbbbbbbb");
        var alexNow = Assert.Single(joined);
        Assert.NotSame(sam, alexNow);                    // not Sam's seat, though it has Sam's old number
        Assert.Equal((1, "Alex", "bbbbbbbbbbbbbbbb", true), (alexNow.Peer, alexNow.Name, alexNow.PageId, alexNow.Present));
        Assert.Contains(sam, left);                      // Sam's page isn't there under that number any more
        Assert.Equal(new[] { alexNow }, host.Seats);     // and Alex's old seat, under 2, is given up

        link.Hello(2, "Sam", "aaaaaaaaaaaaaaaa");
        Assert.Equal(new[] { "bbbbbbbbbbbbbbbb", "aaaaaaaaaaaaaaaa" }, host.Seats.Select(s => s.PageId));
        Assert.Equal(new[] { "Alex", "Sam" }, host.Seats.Select(s => s.Name));

        // A page from before browsers named themselves is known by its number, as it always was.
        link.Hello(3, "Old", "");
        Assert.Equal("peer3", host.Seats[2].PageId);
    }

    // ---- video ----

    [Fact]
    public async Task APageIsToldWhenThereIsVideoAndItsOfferIsAnsweredByTheVideoServer()
    {
        await Host();
        var offers = new ConcurrentQueue<string>();
        _host.Whep = (sdp, _) =>
        {
            offers.Enqueue(sdp);
            return sdp.Contains("broken") ? throw new IOException("404 from 127.0.0.1:8889 (a detail the page shouldn't see)") : Task.FromResult("v=0 answer to " + sdp);
        };
        var (samPage, _) = Join("Sam");
        Soon(() => samPage.Video != null);
        Assert.False(samPage.Video!.On);

        // No video yet: an offer is turned down without troubling the video server.
        samPage.Offer(1, "v=0 early");
        Soon(() => samPage.WhepAnswers.Count == 1);
        Assert.Equal((1, null, "There is no video right now."), (samPage.WhepAnswers[0].Id, samPage.WhepAnswers[0].Sdp, samPage.WhepAnswers[0].Error));
        Assert.Empty(offers);

        var ice = new[] { new RemoteIceServer("stun:stun.example:3478"), new RemoteIceServer("turn:turn.example:3478", "user", "secret") };
        _host.SetVideo(ice);
        Soon(() => samPage.Video!.On);
        Assert.Equal(ice, samPage.Video!.Ice);
        var (latePage, _) = Join("Lee");
        Soon(() => latePage.Video is { On: true });

        samPage.Offer(2, "v=0 offer");
        Soon(() => samPage.WhepAnswers.Count == 2);
        Assert.Equal((2, "v=0 answer to v=0 offer"), (samPage.WhepAnswers[1].Id, samPage.WhepAnswers[1].Sdp));
        Assert.Empty(latePage.WhepAnswers);   // an answer goes only to the page that asked

        // The video server refusing, an offer far too long, and an empty one: each gets a plain "no".
        samPage.Offer(3, "v=0 broken");
        samPage.Offer(4, "v=0 " + new string('x', RemoteHost.MaxSdpLength));
        samPage.Offer(5, "");
        Soon(() => samPage.WhepAnswers.Count == 5);
        Assert.All(samPage.WhepAnswers.Skip(2), a => Assert.Null(a.Sdp));
        Assert.Equal("The video couldn't be started.", samPage.WhepAnswers.First(a => a.Id == 3).Error);
        Assert.Equal(new[] { "v=0 offer", "v=0 broken" }, offers);

        _host.SetVideo(null);
        Soon(() => samPage.Video is { On: false } && latePage.Video is { On: false });
    }

    private sealed class FakeVideoServer(System.Net.HttpStatusCode status, string body) : HttpMessageHandler
    {
        public string? Offer, ContentType;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Offer = await request.Content!.ReadAsStringAsync(ct);
            ContentType = request.Content.Headers.ContentType?.MediaType;
            return new HttpResponseMessage(status) { Content = new StringContent(body) };
        }
    }

    [Fact]
    public async Task TheVideoServerIsAskedTheWhepWay()
    {
        var server = new FakeVideoServer(System.Net.HttpStatusCode.Created, "v=0 o=- 1 1 IN IP4 127.0.0.1");
        using var whep = new WhepClient(new Uri("http://127.0.0.1:8889/game/whep"), server);
        Assert.StartsWith("v=0", await whep.OfferAsync("v=0 offer", CancellationToken.None));
        Assert.Equal(("v=0 offer", "application/sdp"), (server.Offer, server.ContentType));

        using var noStream = new WhepClient(new Uri("http://127.0.0.1:8889/game/whep"), new FakeVideoServer(System.Net.HttpStatusCode.NotFound, "no stream is available on path 'game'"));
        var e = await Assert.ThrowsAsync<IOException>(() => noStream.OfferAsync("v=0 offer", CancellationToken.None));
        Assert.Contains("404", e.Message);
        using var rubbish = new WhepClient(new Uri("http://127.0.0.1:8889/game/whep"), new FakeVideoServer(System.Net.HttpStatusCode.OK, "<html>"));
        await Assert.ThrowsAsync<IOException>(() => rubbish.OfferAsync("v=0 offer", CancellationToken.None));
    }

    // ---- frames that go missing, come late or come twice (no relay: straight into the tunnel) ----

    private static readonly RemoteCharacteristic[] SquareChars = { new(SquareUuids.Cmd, "c"), new(SquareUuids.Evt, "rn") };

    private sealed class Wire
    {
        public readonly ConcurrentQueue<RemoteMessage> Sent = new();
        public readonly ConcurrentQueue<string> Log = new();
        public readonly GattTunnel Tunnel;

        public Wire()
        {
            Tunnel = new GattTunnel(json => Sent.Enqueue(RemoteMessage.Parse(json)!), Log.Enqueue) { ReadTimeout = TimeSpan.FromMilliseconds(300) };
            From(new RemoteMessage(RemoteMessage.Hello) { Name = "Sam", Monitor = "square" });
        }

        public void From(RemoteMessage m) => Tunnel.Receive(m.ToJson());

        public RemoteMessage Next(string type)
        {
            RemoteMessage? found = null;
            Soon(() => (found = Sent.FirstOrDefault(m => m.Type == type)) != null, $"The game never sent '{type}'");
            return found!;
        }

        public async Task<GattConnection> Open()
        {
            var connecting = Tunnel.ConnectAsync(CancellationToken.None);
            int number = Sent.Last(m => m.Type == RemoteMessage.Connect).Connection;
            From(new RemoteMessage(RemoteMessage.Gatt) { Connection = number, Connected = true, Characteristics = SquareChars });
            return await connecting.WaitAsync(TimeSpan.FromSeconds(10));
        }
    }

    [Fact]
    public async Task AnAnswerThatNeverComesIsReportedNotWaitedForForever()
    {
        var wire = new Wire();
        var c = await wire.Open();
        Assert.Null(await c.ReadAsync(SquareUuids.Evt, CancellationToken.None));   // the read's answer was lost

        // An answer that comes after its request was given up on, or twice, or to nothing at all, changes nothing.
        var reading = c.ReadAsync(SquareUuids.Evt, CancellationToken.None);
        int id = wire.Sent.Last(m => m.Type == RemoteMessage.Read).Id;
        wire.From(new RemoteMessage(RemoteMessage.Done) { Id = id - 1, Ok = true, Bytes = new byte[] { 9 } });
        wire.From(new RemoteMessage(RemoteMessage.Done) { Id = id, Ok = true, Bytes = new byte[] { 1, 2 } });
        wire.From(new RemoteMessage(RemoteMessage.Done) { Id = id, Ok = true, Bytes = new byte[] { 3 } });
        wire.From(new RemoteMessage(RemoteMessage.Done) { Id = 12345, Ok = false });
        Assert.Equal(new byte[] { 1, 2 }, await reading);
    }

    [Fact]
    public async Task AWriteThatFailsDropsTheConnectionAndOneWhoseAnswerIsLostDoesNot()
    {
        var wire = new Wire();
        var c = await wire.Open();
        var dropped = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        c.Dropped += reason => dropped.TrySetResult(reason);

        c.Write(SquareUuids.Cmd, new byte[] { 1 }, withResponse: false);
        wire.Next(RemoteMessage.Write);
        await Task.Delay(500);   // past the wait for its answer, which never comes
        Assert.False(dropped.Task.IsCompleted);

        c.Write(SquareUuids.Cmd, new byte[] { 2 }, withResponse: false);
        Soon(() => wire.Sent.Count(m => m.Type == RemoteMessage.Write) == 2);
        wire.From(new RemoteMessage(RemoteMessage.Done) { Id = wire.Sent.Last(m => m.Type == RemoteMessage.Write).Id, Error = "NetworkError" });
        Assert.Contains("NetworkError", await dropped.Task.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Throws<IOException>(() => c.Write(SquareUuids.Cmd, new byte[] { 3 }, withResponse: false));
    }

    [Fact]
    public async Task NewsOfAnOldConnectionIsNotTakenForTheNewOne()
    {
        var wire = new Wire();
        var first = await wire.Open();
        var second = await wire.Open();   // the game gave up on the first and asked again
        var heard = new ConcurrentQueue<byte>();
        string? dropped = null;
        second.Notified += (_, data) => heard.Enqueue(data[0]);
        second.Dropped += reason => dropped = reason;

        // Late frames from the first connection: a notification, and word that it dropped.
        wire.From(new RemoteMessage(RemoteMessage.Notify) { Connection = first.Number, Characteristic = SquareUuids.Evt, Bytes = new byte[] { 1 } });
        wire.From(new RemoteMessage(RemoteMessage.Gatt) { Connection = first.Number, Error = "The monitor disconnected" });
        wire.From(new RemoteMessage(RemoteMessage.Notify) { Connection = second.Number, Characteristic = SquareUuids.Evt, Bytes = new byte[] { 2 } });
        Assert.Equal(new byte[] { 2 }, heard);
        Assert.Null(dropped);

        // And the page saying it was reloaded (it holds no connection) does drop the one in use.
        wire.From(new RemoteMessage(RemoteMessage.Hello) { Name = "Sam", Monitor = "square" });
        Assert.Equal("The player's page was reloaded", dropped);
    }

    public void Dispose()
    {
        foreach (var d in _cleanup) d.Dispose();
        _relay.Dispose();
    }
}
