using GrimesGolf.Core.Garmin;
using GrimesGolf.Core.Square;
using GrimesGolf.Online.Remote;
using GrimesGolf.Online.Transport;

namespace GrimesGolf.Online.Tests;

/// <summary>A monitor as a browser sees it: characteristics to read, write and be notified by.</summary>
public interface IFakeGatt
{
    IReadOnlyList<RemoteCharacteristic> Characteristics { get; }
    event Action<Guid, byte[]>? Notified;
    event Action? Dropped;
    Task ConnectAsync();
    void Disconnect();
    /// <summary>Null: the read is refused.</summary>
    byte[]? Read(Guid characteristic);
    void Write(Guid characteristic, byte[] data);
}

/// <summary>
/// What wwwroot/play/play.js does, in C#: joins the lobby, says hello, and does what the game asks of the monitor,
/// one operation at a time and in order.
/// </summary>
public sealed class FakePage : IDisposable
{
    private readonly ILobbyLink _link;
    private readonly IFakeGatt _gatt;
    private readonly string _monitor, _name;
    private readonly object _gate = new();
    private readonly HashSet<Guid> _subscribed = new();
    private int _connection;
    private bool _connected;

    private readonly List<RemoteMessage> _asked = new();

    /// <summary>Everything the game has asked of the page so far.</summary>
    public IReadOnlyList<RemoteMessage> Asked { get { lock (_gate) return _asked.ToList(); } }

    /// <summary>The last turn the game told the page of, and the lines it was sent.</summary>
    public RemoteMessage? Turn => Asked.LastOrDefault(m => m.Type == RemoteMessage.Turn);
    public IReadOnlyList<string> Said => Asked.Where(m => m.Type == RemoteMessage.Say).Select(m => m.Text!).ToList();

    /// <summary>What the game last said about video, and its answers to this page's offers.</summary>
    public RemoteMessage? Video => Asked.LastOrDefault(m => m.Type == RemoteMessage.Video);
    public IReadOnlyList<RemoteMessage> WhepAnswers => Asked.Where(m => m.Type == RemoteMessage.Whep).ToList();

    /// <summary>The page's WebRTC offer for the video.</summary>
    public void Offer(int id, string sdp) => Send(new RemoteMessage(RemoteMessage.Whep) { Id = id, Sdp = sdp });

    /// <summary>One of the page's buttons.</summary>
    public void Press(string command) => Send(new RemoteMessage(RemoteMessage.Press) { Command = command });

    /// <summary>The browser's own name for itself (it survives the relay forgetting everything).</summary>
    public string PageId { get; }

    public FakePage(ILobbyLink link, IFakeGatt gatt, string monitor, string name = "Sam", string? pageId = null)
    {
        PageId = pageId ?? Guid.NewGuid().ToString("N");
        _link = link;
        _gatt = gatt;
        _monitor = monitor;
        _name = name;
        _gatt.Notified += (from, data) =>
        {
            lock (_gate)
                if (_connected && _subscribed.Contains(from))
                    Send(new RemoteMessage(RemoteMessage.Notify) { Connection = _connection, Characteristic = from, Bytes = data });
        };
        _gatt.Dropped += () =>
        {
            lock (_gate)
            {
                if (!_connected) return;
                _connected = false;
                Send(new RemoteMessage(RemoteMessage.Gatt) { Connection = _connection, Error = "The monitor disconnected" });
            }
        };
        _link.Event += OnEvent;
    }

    private void Send(RemoteMessage m) => _link.Send(m.ToJson());

    private void OnEvent(LinkEvent e)
    {
        if (e is LinkEvent.Opened)
            Send(new RemoteMessage(RemoteMessage.Hello) { Name = _name, Page = PageId, Monitor = _monitor, Connection = _connected ? _connection : 0 });
        if (e is not LinkEvent.Message { Data: var data } || RemoteMessage.Parse(data) is not { } m) return;
        lock (_gate)
        {
            _asked.Add(m);
            bool mine = _connected && m.Connection == _connection;
            switch (m.Type)
            {
                case RemoteMessage.Connect:
                    _subscribed.Clear();
                    _connection = m.Connection;
                    _gatt.ConnectAsync().GetAwaiter().GetResult();
                    _connected = true;
                    Send(new RemoteMessage(RemoteMessage.Gatt) { Connection = m.Connection, Connected = true, Characteristics = _gatt.Characteristics });
                    break;
                case RemoteMessage.Disconnect when mine:
                    _connected = false;
                    _gatt.Disconnect();
                    break;
                case RemoteMessage.Subscribe:
                    bool can = mine && _gatt.Characteristics.Any(c => c.Uuid == m.Characteristic && (c.Can('n') || c.Can('i')));
                    if (can) _subscribed.Add(m.Characteristic!.Value);
                    Send(new RemoteMessage(RemoteMessage.Done) { Id = m.Id, Ok = can, Error = can ? null : "NotSupportedError" });
                    break;
                case RemoteMessage.Read:
                    var value = mine ? _gatt.Read(m.Characteristic!.Value) : null;
                    Send(new RemoteMessage(RemoteMessage.Done) { Id = m.Id, Ok = value != null, Bytes = value, Error = value == null ? "SecurityError" : null });
                    break;
                case RemoteMessage.Write:
                    if (mine) foreach (var chunk in m.Chunks!) _gatt.Write(m.Characteristic!.Value, chunk);
                    Send(new RemoteMessage(RemoteMessage.Done) { Id = m.Id, Ok = mine, Error = mine ? null : "NetworkError" });
                    break;
            }
        }
    }

    public void Dispose() => _link.Dispose();
}

/// <summary>The fake R10 behind GATT characteristics, as a real one is.</summary>
public sealed class FakeR10Gatt : IFakeGatt
{
    public FakeR10Device Device { get; } = new() { StepMs = 0 };

    public FakeR10Gatt()
    {
        Device.Notified += (from, data) => Notified?.Invoke(from == R10Characteristic.Battery ? R10Uuids.BatteryLevel : R10Uuids.Notify, data);
        Device.Disconnected += () => Dropped?.Invoke();
    }

    public IReadOnlyList<RemoteCharacteristic> Characteristics { get; } = new RemoteCharacteristic[]
    {
        new(R10Uuids.Notify, "n"), new(R10Uuids.Write, "wc"), new(R10Uuids.NotifyChannel0, "n"), new(R10Uuids.WriteChannel0, "wc"),
        new(R10Uuids.ControlPoint, "wi"), new(R10Uuids.BatteryLevel, "rn"),
        new(R10Uuids.ModelNumber, "r"), new(R10Uuids.SerialNumber, "r"), new(R10Uuids.FirmwareRevision, "r"),
    };

    public event Action<Guid, byte[]>? Notified;
    public event Action? Dropped;
    public List<Guid> WrittenTo { get; } = new();

    public Task ConnectAsync() => Device.ConnectAsync(CancellationToken.None);
    public void Disconnect() => Device.DisconnectAsync();

    public byte[]? Read(Guid c) =>
        c == R10Uuids.BatteryLevel ? new[] { (byte)Device.BatteryLevel }
        : c == R10Uuids.ModelNumber ? "Approach R10"u8.ToArray()
        : c == R10Uuids.FirmwareRevision ? "4.40"u8.ToArray()
        : null;   // the serial number: a browser won't read it

    public void Write(Guid c, byte[] data)
    {
        WrittenTo.Add(c);
        Device.WriteAsync(data, CancellationToken.None);
    }
}

/// <summary>A pretend Square at the level of its packets: answers heartbeats and club requests, and sends a ball when hit.</summary>
public sealed class FakeSquareGatt : IFakeGatt
{
    public IReadOnlyList<RemoteCharacteristic> Characteristics { get; } = new RemoteCharacteristic[]
    {
        new(SquareUuids.Cmd, "c"), new(SquareUuids.Evt, "n"),
        new(SquareUuids.DeviceId, "r"), new(SquareUuids.HardwareVersion, "r"), new(SquareUuids.FirmwareVersion, "r"),
    };

    public event Action<Guid, byte[]>? Notified;
    public event Action? Dropped;
    public List<byte[]> Commands { get; } = new();
    public bool AnswerClub { get; set; } = true;

    public Task ConnectAsync() => Task.CompletedTask;
    public void Disconnect() { }
    public void Drop() => Dropped?.Invoke();

    public byte[]? Read(Guid c) =>
        c == SquareUuids.DeviceId ? "SQ123"u8.ToArray() : c == SquareUuids.HardwareVersion ? "3.1"u8.ToArray()
        : c == SquareUuids.FirmwareVersion ? "{\"fw\":\"1.0\"}"u8.ToArray() : null;

    public void Write(Guid c, byte[] d)
    {
        lock (Commands) Commands.Add(d);
        if (d[1] == SquareCommandBuilder.CmdHeartbeat) Notify(0x11, 0x03, d[2], (byte)SquareDeviceState.Detecting, 0, 4, 7, 0, 0);
        if (d[1] == SquareCommandBuilder.CmdRequestClubMetrics && AnswerClub) Notify(Club(0x03, -150, 220));
    }

    public void Hit(short speed, short launch, short direction, short spin) => Notify(Ball(speed, launch, direction, spin, 0, spin, 0));

    private void Notify(params byte[] data) => Notified?.Invoke(SquareUuids.Evt, data);

    private static byte[] Ball(params short[] fields)
    {
        var b = new byte[17];
        b[0] = 0x11; b[1] = 0x02; b[2] = 0x37;
        for (int i = 0; i < fields.Length; i++) BitConverter.TryWriteBytes(b.AsSpan(3 + i * 2), fields[i]);
        return b;
    }

    private static byte[] Club(byte mask, params short[] fields)
    {
        var b = new byte[19];
        b[0] = 0x11; b[1] = 0x07; b[2] = mask;
        for (int i = 0; i < 8; i++) BitConverter.TryWriteBytes(b.AsSpan(3 + i * 2), i < fields.Length ? fields[i] : (short)-1);
        return b;
    }
}
