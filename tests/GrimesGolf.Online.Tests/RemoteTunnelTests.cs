using System.Collections.Concurrent;
using System.Net.WebSockets;
using Microsoft.AspNetCore.Mvc.Testing;
using GrimesGolf.Bluetooth;
using GrimesGolf.Core;
using GrimesGolf.Core.Garmin;
using GrimesGolf.Core.Monitors;
using GrimesGolf.Core.Square;
using GrimesGolf.Online.Remote;
using GrimesGolf.Online.Transport;
using Xunit;

namespace GrimesGolf.Online.Tests;

/// <summary>
/// The monitor sessions over a browser's Bluetooth: the real relay in-process, a <see cref="FakePage"/> standing in
/// for play.js, and the fake monitors behind it. Lag is added on the game's side of the relay, both ways.
/// </summary>
public sealed class RemoteTunnelTests : IDisposable
{
    private static readonly RelayClientOptions Fast = new()
    {
        FirstRetry = TimeSpan.FromMilliseconds(50), MaxRetry = TimeSpan.FromMilliseconds(200),
        PingEvery = TimeSpan.FromMilliseconds(200), DeadAfter = TimeSpan.FromSeconds(3),
    };

    private readonly WebApplicationFactory<Program> _relay = new();
    private readonly List<IDisposable> _cleanup = new();
    private readonly ConcurrentQueue<string> _log = new();

    private Func<CancellationToken, Task<WebSocket>> Connect => ct => _relay.Server.CreateWebSocketClient().ConnectAsync(new Uri("ws://localhost/ws"), ct);

    private static async Task<T> Soon<T>(Task<T> task, int seconds = 30) =>
        await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(seconds))) == task ? await task : throw new TimeoutException();

    /// <summary>A lobby with the game hosting and one page in it; the page's tunnel once it has said hello.</summary>
    private async Task<(GattTunnel Tunnel, FakePage Page, RelayClient PageLink)> Lobby(IFakeGatt gatt, string monitor, int lagMs)
    {
        var hostLink = new RelayClient(Connect, RelayRole.Host, null, Guid.NewGuid().ToString("N"), Fast);
        var opened = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        hostLink.Event += e => { if (e is LinkEvent.Opened o) opened.TrySetResult(o.Code); };
        var lagged = new DelayedLink(hostLink, TimeSpan.FromMilliseconds(lagMs / 2.0));
        var host = new RemoteHost(lagged, _log.Enqueue);
        var joined = new TaskCompletionSource<GattTunnel>(TaskCreationOptions.RunContinuationsAsynchronously);
        host.PageJoined += seat => { Assert.Equal(monitor, seat.Monitor); joined.TrySetResult(seat.Tunnel); };
        _cleanup.Add(host);
        _cleanup.Add(lagged);
        hostLink.Start();

        var pageLink = new RelayClient(Connect, RelayRole.Join, await Soon(opened.Task), Guid.NewGuid().ToString("N"), Fast);
        var page = new FakePage(pageLink, gatt, monitor);
        _cleanup.Add(page);
        pageLink.Start();
        return (await Soon(joined.Task), page, pageLink);
    }

    private static readonly RangeShot[] Round =
    {
        new(150, 12, -1.5, 2800, 4, 102, null), new(112, 18, 2, 7600, -3, 84, null), new(96, 24, 0.5, 9100, 1, 78, null),
    };

    /// <summary>The fake R10's shots as a session over <paramref name="newLink"/> reports them.</summary>
    private async Task<List<MonitorShot>> R10Shots(Func<IR10Link> newLink, FakeR10Device device)
    {
        var session = new R10Session(newLink, _log.Enqueue) { KeepAliveInterval = TimeSpan.FromMinutes(5) };
        var shots = new BlockingCollection<MonitorShot>();
        var ready = new SemaphoreSlim(0);
        var ended = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        session.Shot += shots.Add;
        session.ReadinessChanged += r => { if (r.Ready) ready.Release(); };
        session.Ended += r => ended.TrySetResult(r);
        var running = Task.Run(() => session.RunAsync("I7", leftHanded: false));
        Assert.True(await ready.WaitAsync(TimeSpan.FromSeconds(60)), "Never ready: " + (ended.Task.IsCompleted ? ended.Task.Result : "") + " | " + string.Join(" | ", _log));

        var seen = new List<MonitorShot>();
        foreach (var shot in Round)
        {
            device.Hit(shot);
            Assert.True(shots.TryTake(out var s, TimeSpan.FromSeconds(15)), "No shot: " + string.Join(" | ", _log));
            seen.Add(s!);
        }
        session.Stop();
        await running.WaitAsync(TimeSpan.FromSeconds(30));
        return seen;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(300)]
    [InlineData(1000)]
    public async Task TheR10SessionGivesTheSameShotsThroughABrowser(int lagMs)
    {
        var direct = new FakeR10Device { StepMs = 0 };
        var expected = await R10Shots(() => direct, direct);

        var gatt = new FakeR10Gatt();
        var (tunnel, page, _) = await Lobby(gatt, "r10", lagMs);
        var remote = await R10Shots(() => new RemoteR10Link(tunnel, _log.Enqueue), gatt.Device);

        Assert.Equal(expected.Select(s => s.Input), remote.Select(s => s.Input));
        // The 2812/2822 pair, as on Windows, and a frame's chunks together in one message.
        Assert.All(gatt.WrittenTo, to => Assert.Equal(R10Uuids.Write, to));
        Assert.Contains(page.Asked, m => m.Type == RemoteMessage.Write && m.Chunks!.Count > 1);
        // Stopping the session has the page let go of the monitor (the message takes the lag to arrive).
        Assert.True(SpinWait.SpinUntil(() => page.Asked.Any(m => m.Type == RemoteMessage.Disconnect), TimeSpan.FromSeconds(5)));
        Assert.DoesNotContain(_log, l => l.Contains("No answer"));
    }

    private sealed class SquareRun
    {
        public readonly MonitorSession Session;
        public readonly BlockingCollection<(BallMetricsEvent Ball, ClubMetricsEvent? Club)> Shots = new();
        public readonly TaskCompletionSource<SquareDeviceInfo> Info = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource<string> Ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource<SquareDeviceState> State = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public SquareRun(GattTunnel tunnel, Action<string> log)
        {
            Session = new MonitorSession(() => new RemoteSquareLink(tunnel), log);
            Session.Shot += (b, c) => Shots.Add((b, c));
            Session.InfoRead += i => Info.TrySetResult(i);
            Session.Ended += r => Ended.TrySetResult(r);
            Session.StateChanged += s => State.TrySetResult(s);
            _ = Task.Run(() => Session.RunAsync("I7", leftHanded: true));
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(300)]
    public async Task TheSquareSessionArmsAndReportsShotsThroughABrowser(int lagMs)
    {
        var gatt = new FakeSquareGatt();
        var (tunnel, _, _) = await Lobby(gatt, "square", lagMs);
        var run = new SquareRun(tunnel, _log.Enqueue);

        var info = await Soon(run.Info.Task);
        Assert.Equal(("SQ123", "3.1"), (info.Serial, info.HardwareVersion));
        Assert.Equal(SquareDeviceState.Detecting, await Soon(run.State.Task));
        // Armed in the app's order: query, session info, heartbeat, club, heartbeat, detect.
        byte[] order;
        lock (gatt.Commands) order = gatt.Commands.Take(6).Select(c => c[1]).ToArray();
        Assert.Equal(new[]
        {
            SquareCommandBuilder.CmdQuery, SquareCommandBuilder.CmdSessionInfo, SquareCommandBuilder.CmdHeartbeat,
            SquareCommandBuilder.CmdClubSelect, SquareCommandBuilder.CmdHeartbeat, SquareCommandBuilder.CmdDetectBall,
        }, order);

        gatt.Hit(6700, 1250, -150, 2800);
        Assert.True(run.Shots.TryTake(out var shot, TimeSpan.FromSeconds(10)), string.Join(" | ", _log));
        Assert.Equal((67.0, 12.5, -1.5, 2800), (shot.Ball.BallSpeedWps, shot.Ball.LaunchDeg, shot.Ball.DirectionDeg, shot.Ball.TotalSpinRpm));
        Assert.Equal((-1.5, 2.2), (shot.Club?.PathDeg, shot.Club?.FaceDeg));   // the club answer made it back inside its 0.8 s

        run.Session.Stop();
        Assert.Equal("Disconnected", await Soon(run.Ended.Task));
    }

    [Fact]
    public async Task AMonitorThatDropsEndsTheSession()
    {
        var gatt = new FakeSquareGatt();
        var (tunnel, _, _) = await Lobby(gatt, "square", 0);
        var run = new SquareRun(tunnel, _log.Enqueue);
        await Soon(run.State.Task);
        gatt.Drop();
        Assert.Equal("Link dropped", await Soon(run.Ended.Task));
    }

    [Fact]
    public async Task APageThatLeavesEndsTheSessionAndANewOneWaitsForItToComeBack()
    {
        var gatt = new FakeSquareGatt();
        var (tunnel, page, pageLink) = await Lobby(gatt, "square", 0);
        var run = new SquareRun(tunnel, _log.Enqueue);
        await Soon(run.State.Task);
        page.Dispose();   // the tab closed
        Assert.Equal("Link dropped", await Soon(run.Ended.Task));

        // The game tries again; nothing happens until a page is back, and then it connects.
        var again = new SquareRun(tunnel, _log.Enqueue);
        await Task.Delay(300);
        Assert.False(again.Info.Task.IsCompleted);
        var back = new RelayClient(Connect, RelayRole.Join, pageLink.Code, Guid.NewGuid().ToString("N"), Fast);
        _cleanup.Add(new FakePage(back, gatt, "square"));
        back.Start();
        // A different browser gets a different tunnel: the session on the old one keeps waiting for its own page.
        await Task.Delay(300);
        Assert.False(again.Info.Task.IsCompleted);
        again.Session.Stop();
        Assert.Equal("Disconnected", await Soon(again.Ended.Task));
    }

    [Fact]
    public void MessagesSurviveTheTripAndRubbishIsRefused()
    {
        var m = new RemoteMessage(RemoteMessage.Write)
        {
            Id = 7, Connection = 2, Characteristic = R10Uuids.Write, WithResponse = true, Chunks = new[] { new byte[] { 1, 2, 3 }, new byte[] { 255 } },
        };
        var back = RemoteMessage.Parse(m.ToJson())!;
        Assert.Equal((7, 2, R10Uuids.Write, true), (back.Id, back.Connection, back.Characteristic!.Value, back.WithResponse));
        Assert.Equal(m.Chunks, back.Chunks);
        var gatt = RemoteMessage.Parse("{\"t\":\"gatt\",\"conn\":1,\"connected\":true,\"chars\":[{\"u\":\"86602101-6b7e-439a-bdd1-489a3213e9bb\",\"p\":\"c\"},{\"u\":\"nope\"}]}")!;
        Assert.Equal(new[] { new RemoteCharacteristic(SquareUuids.Cmd, "c") }, gatt.Characteristics);
        foreach (var bad in new[] { "", "[]", "{\"id\":1}", "{\"t\":\"notify\",\"bytes\":\"!!\"}", "{\"t\":\"write\",\"chunks\":[5]}" })
            Assert.Null(RemoteMessage.Parse(bad));
    }

    public void Dispose()
    {
        foreach (var d in _cleanup) d.Dispose();
        _relay.Dispose();
    }
}
