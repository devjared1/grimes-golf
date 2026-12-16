using System.Collections.Concurrent;

namespace GrimesGolf.Online.Remote;

/// <summary>
/// A launch monitor on the far side of a browser: the page holds the Bluetooth connection (Web Bluetooth) and this
/// passes the game's reads, writes and subscriptions to it and its notifications back, through the relay. One per
/// page. <see cref="RemoteSquareLink"/> and <see cref="RemoteR10Link"/> sit on top, so the monitor sessions run as
/// they do over a local link.
/// <para>
/// The relay keeps messages in order, which is all the monitor protocols need of it. Writes aren't waited for (a
/// round trip each would be slow): they go out in order, a few together, and one that fails drops the connection.
/// </para>
/// </summary>
public sealed class GattTunnel
{
    /// <summary>How long a read or a write's failure may take to come back.</summary>
    public TimeSpan ReadTimeout { get; init; } = TimeSpan.FromSeconds(10);
    /// <summary>Subscribing can raise the operating system's pairing prompt (the R10), which a person has to answer.</summary>
    public TimeSpan SubscribeTimeout { get; init; } = TimeSpan.FromSeconds(60);
    /// <summary>Writes made within this long of each other go in one message.</summary>
    public TimeSpan WriteBatch { get; init; } = TimeSpan.FromMilliseconds(8);

    private readonly Action<string> _send, _log;
    private readonly object _gate = new();
    private readonly ConcurrentDictionary<int, TaskCompletionSource<RemoteMessage>> _pending = new();
    private int _nextId, _connections;
    private GattConnection? _current;
    private bool _pagePresent;

    /// <param name="send">Sends one message to the page (the relay's <c>send</c> to its peer).</param>
    public GattTunnel(Action<string> send, Action<string> log)
    {
        _send = send;
        _log = log;
    }

    /// <summary>What the page said about its player and monitor, once it has (and again whenever it comes back).</summary>
    public RemoteMessage? Hello { get; private set; }
    public event Action<RemoteMessage>? HelloReceived;

    /// <summary>
    /// Asks the page for a fresh connection to its monitor and waits for it: as long as it takes, since the player
    /// may not have picked the monitor yet (the browser only lets a tap do that). Any earlier connection is dropped.
    /// </summary>
    public async Task<GattConnection> ConnectAsync(CancellationToken ct)
    {
        GattConnection c;
        lock (_gate)
        {
            _current?.Drop("Replaced by a new connection");
            c = _current = new GattConnection(this, ++_connections);
            if (_pagePresent) Send(new RemoteMessage(RemoteMessage.Connect) { Connection = c.Number });
        }
        using (ct.Register(() => c.Opened.TrySetCanceled(ct)))
        {
            try { await c.Opened.Task; }
            catch (OperationCanceledException) { Close(c); throw; }
        }
        return c;
    }

    /// <summary>A message from the page.</summary>
    public void Receive(string data)
    {
        if (RemoteMessage.Parse(data) is { } m) Receive(m);
        else _log("A message from the page wasn't understood");
    }

    public void Receive(RemoteMessage m)
    {
        switch (m.Type)
        {
            case RemoteMessage.Hello:
                Hello = m;
                lock (_gate)
                {
                    _pagePresent = true;
                    // It says which connection it still holds (none, after a reload). A page that has just arrived
                    // hasn't heard what is wanted of it.
                    if (_current is { Closed: false } wanted)
                    {
                        if (!wanted.Opened.Task.IsCompleted) Send(new RemoteMessage(RemoteMessage.Connect) { Connection = wanted.Number });
                        else if (m.Connection != wanted.Number) wanted.Drop("The player's page was reloaded");
                    }
                }
                HelloReceived?.Invoke(m);
                break;
            case RemoteMessage.Gatt:
                GattConnection? c;
                lock (_gate) c = _current;
                if (c == null || m.Connection != c.Number) break;   // about a connection already given up on
                if (m.Connected)
                {
                    c.Characteristics = m.Characteristics ?? Array.Empty<RemoteCharacteristic>();
                    c.Opened.TrySetResult(true);
                }
                else if (c.Opened.Task.IsCompleted) c.Drop(m.Error ?? "The monitor disconnected");
                else if (m.Error != null) _log($"The page couldn't connect to the monitor: {m.Error}");   // it can try again
                break;
            case RemoteMessage.Done:
                if (_pending.TryRemove(m.Id, out var waiting)) waiting.TrySetResult(m);
                break;
            case RemoteMessage.Notify:
                lock (_gate) c = _current;
                if (c is { Closed: false } && m.Connection == c.Number && m.Characteristic is { } from && m.Bytes != null) c.RaiseNotified(from, m.Bytes);
                break;
        }
    }

    /// <summary>The page has gone from the lobby (closed, asleep, or its connection dropped): so has its monitor.</summary>
    public void PageLeft()
    {
        lock (_gate)
        {
            _pagePresent = false;
            if (_current is { } c && c.Opened.Task.IsCompleted) c.Drop("The player's browser disconnected");
        }
    }

    internal void Send(RemoteMessage m) => _send(m.ToJson());

    internal async Task<RemoteMessage?> RequestAsync(RemoteMessage m, TimeSpan timeout, CancellationToken ct)
    {
        int id = Interlocked.Increment(ref _nextId);
        var answer = new TaskCompletionSource<RemoteMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[id] = answer;
        try
        {
            Send(m with { Id = id });
            return await answer.Task.WaitAsync(timeout, ct);
        }
        catch (TimeoutException) { return null; }
        finally { _pending.TryRemove(id, out _); }
    }

    internal int NextId() => Interlocked.Increment(ref _nextId);

    internal void ExpectFailure(int id, GattConnection c)
    {
        // A write's answer only matters if it failed; it is forgotten after a while either way.
        var answer = new TaskCompletionSource<RemoteMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[id] = answer;
        _ = answer.Task.WaitAsync(ReadTimeout).ContinueWith(t =>
        {
            _pending.TryRemove(id, out _);
            if (t.IsCompletedSuccessfully && !t.Result.Ok) c.Drop($"A write to the monitor failed: {t.Result.Error ?? "no reason given"}");
        }, TaskScheduler.Default);
    }

    internal void Close(GattConnection c)
    {
        lock (_gate)
        {
            if (c.Closed) return;
            c.MarkClosed();
            if (_pagePresent) Send(new RemoteMessage(RemoteMessage.Disconnect) { Connection = c.Number });
        }
    }
}

/// <summary>One connection to the monitor through the page, from <see cref="GattTunnel.ConnectAsync"/> until it drops or is closed.</summary>
public sealed class GattConnection
{
    private readonly GattTunnel _tunnel;
    private readonly object _writeGate = new();
    private List<(Guid To, bool WithResponse, byte[] Data)> _writes = new();
    private bool _flushing;
    private int _dropped;

    internal GattConnection(GattTunnel tunnel, int number)
    {
        _tunnel = tunnel;
        Number = number;
    }

    internal int Number { get; }
    internal TaskCompletionSource<bool> Opened { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal bool Closed { get; private set; }
    internal void MarkClosed() => Closed = true;

    /// <summary>Every characteristic the page found in the services it was allowed to see.</summary>
    public IReadOnlyList<RemoteCharacteristic> Characteristics { get; internal set; } = Array.Empty<RemoteCharacteristic>();

    /// <summary>Raised in the order the monitor sent them, on the relay's thread.</summary>
    public event Action<Guid, byte[]>? Notified;
    /// <summary>The monitor, the page or the relay connection dropped. Raised once.</summary>
    public event Action<string>? Dropped;

    public RemoteCharacteristic? Find(Guid uuid) => Characteristics.FirstOrDefault(c => c.Uuid == uuid);

    internal void RaiseNotified(Guid from, byte[] data) => Notified?.Invoke(from, data);

    internal void Drop(string reason)
    {
        if (Interlocked.Exchange(ref _dropped, 1) != 0) return;
        Opened.TrySetException(new IOException(reason));
        Dropped?.Invoke(reason);
    }

    /// <summary>Starts notifications (or indications) from a characteristic. Throws if the page couldn't.</summary>
    public async Task SubscribeAsync(Guid characteristic, CancellationToken ct)
    {
        var r = await _tunnel.RequestAsync(new RemoteMessage(RemoteMessage.Subscribe) { Connection = Number, Characteristic = characteristic },
                                           _tunnel.SubscribeTimeout, ct)
                ?? throw new IOException("The player's browser didn't answer.");
        if (!r.Ok) throw new IOException(r.Error ?? "The browser couldn't subscribe.");
    }

    /// <summary>Reads a characteristic's value: null if it couldn't be read, or no answer came in time.</summary>
    public async Task<byte[]?> ReadAsync(Guid characteristic, CancellationToken ct)
    {
        var r = await _tunnel.RequestAsync(new RemoteMessage(RemoteMessage.Read) { Connection = Number, Characteristic = characteristic },
                                           _tunnel.ReadTimeout, ct);
        return r is { Ok: true } ? r.Bytes ?? Array.Empty<byte>() : null;
    }

    /// <summary>Queues a write. Writes reach the monitor in the order they're made.</summary>
    public void Write(Guid characteristic, byte[] data, bool withResponse)
    {
        if (Closed || _dropped != 0) throw new IOException("The monitor isn't connected.");
        lock (_writeGate)
        {
            _writes.Add((characteristic, withResponse, data));
            if (_flushing) return;
            _flushing = true;
        }
        _ = Task.Delay(_tunnel.WriteBatch).ContinueWith(_ => Flush(), TaskScheduler.Default);
    }

    private void Flush()
    {
        // Sent under the lock, so a second flush can't overtake this one on the way to the relay.
        lock (_writeGate)
        {
            var batch = _writes;
            _writes = new();
            _flushing = false;
            if (Closed || _dropped != 0) return;
            for (int i = 0; i < batch.Count;)
            {
                int j = i;
                while (j < batch.Count && batch[j].To == batch[i].To && batch[j].WithResponse == batch[i].WithResponse) j++;
                int id = _tunnel.NextId();
                _tunnel.ExpectFailure(id, this);
                _tunnel.Send(new RemoteMessage(RemoteMessage.Write)
                {
                    Id = id, Connection = Number, Characteristic = batch[i].To, WithResponse = batch[i].WithResponse,
                    Chunks = batch.GetRange(i, j - i).Select(w => w.Data).ToList(),
                });
                i = j;
            }
        }
    }

    /// <summary>Has the page drop the Bluetooth connection. Nothing more is heard from it.</summary>
    public void Close() => _tunnel.Close(this);
}
