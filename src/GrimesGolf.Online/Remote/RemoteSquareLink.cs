using GrimesGolf.Core.Square;

namespace GrimesGolf.Online.Remote;

/// <summary>
/// A Square on the far side of a browser (see <see cref="GattTunnel"/>): the same commands and notifications as
/// over Bluetooth on this PC, so the Square session doesn't know the difference.
/// </summary>
public sealed class RemoteSquareLink : ISquareDeviceLink
{
    private readonly GattTunnel _tunnel;
    private GattConnection? _connection;
    private bool _withResponse;

    public event Action<byte[]>? DataReceived;
    public event Action? Disconnected;

    public RemoteSquareLink(GattTunnel tunnel) => _tunnel = tunnel;

    /// <summary>
    /// How long a session over this link should wait for a shot's club numbers. On a real monitor through an iPad and a
    /// public relay they came 670 to 930 ms after the ball's, against the 800 ms a session waits by default.
    /// </summary>
    public static readonly TimeSpan ClubWait = TimeSpan.FromSeconds(2);

    public async Task ConnectAsync(CancellationToken ct)
    {
        var c = await _tunnel.ConnectAsync(ct);
        _connection = c;
        var cmd = c.Find(SquareUuids.Cmd);
        if (cmd == null || c.Find(SquareUuids.Evt) == null) throw new IOException("Square GATT service not found.");
        // Without a response, as the official app writes, unless the browser says the monitor only takes the other
        // kind (Bluefy on an iPhone reports it so).
        _withResponse = !cmd.Can('c') && cmd.Can('w');
        c.Notified += (from, data) => { if (from == SquareUuids.Evt) DataReceived?.Invoke(data); };
        c.Dropped += _ => Disconnected?.Invoke();
        await c.SubscribeAsync(SquareUuids.Evt, ct);
    }

    public Task WriteAsync(byte[] command, CancellationToken ct)
    {
        var c = _connection ?? throw new InvalidOperationException("Not connected.");
        c.Write(SquareUuids.Cmd, command, _withResponse);
        return Task.CompletedTask;
    }

    public async Task<SquareDeviceInfo> ReadDeviceInfoAsync()
    {
        var c = _connection ?? throw new InvalidOperationException("Not connected.");
        return new SquareDeviceInfo(
            SquareDeviceInfo.DecodeText(await c.ReadAsync(SquareUuids.DeviceId, CancellationToken.None)),
            SquareDeviceInfo.DecodeText(await c.ReadAsync(SquareUuids.HardwareVersion, CancellationToken.None)),
            SquareDeviceInfo.DecodeText(await c.ReadAsync(SquareUuids.FirmwareVersion, CancellationToken.None)));
    }

    public Task DisconnectAsync()
    {
        _connection?.Close();
        _connection = null;
        return Task.CompletedTask;
    }
}
