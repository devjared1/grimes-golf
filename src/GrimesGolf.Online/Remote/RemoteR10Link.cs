using System.Text;
using GrimesGolf.Core.Garmin;

namespace GrimesGolf.Online.Remote;

/// <summary>
/// A Garmin R10 on the far side of a browser (see <see cref="GattTunnel"/>). It makes the same choices as the
/// Windows link: the 2812/2822 MultiLink channels or channel 0, writes with a response where the R10 offers them,
/// and the measurement and battery notifications where they can be had. Pairing is the browser's business: it asks
/// the player the first time something protected is touched.
/// </summary>
public sealed class RemoteR10Link : IR10Link
{
    private readonly GattTunnel _tunnel;
    private readonly Action<string> _log;
    private GattConnection? _connection;
    private Guid _write;
    private bool _withResponse;

    public event Action<R10Characteristic, byte[]>? Notified;
    public event Action? Disconnected;

    public RemoteR10Link(GattTunnel tunnel, Action<string> log)
    {
        _tunnel = tunnel;
        _log = log;
    }

    public async Task ConnectAsync(CancellationToken ct)
    {
        var c = await _tunnel.ConnectAsync(ct);
        _connection = c;
        var notify = c.Find(R10Uuids.Notify) ?? c.Find(R10Uuids.NotifyChannel0);
        var write = c.Find(R10Uuids.Write) ?? c.Find(R10Uuids.WriteChannel0);
        if (notify == null || write == null) throw new IOException("The R10's MultiLink characteristics weren't found.");
        if (notify.Uuid != R10Uuids.Notify) _log("Using MultiLink channel 0 (2810/2820)");
        _write = write.Uuid;
        _withResponse = write.Can('w');

        var sources = new Dictionary<Guid, R10Characteristic>
        {
            [notify.Uuid] = R10Characteristic.Interface, [R10Uuids.Measurement] = R10Characteristic.Measurement,
            [R10Uuids.ControlPoint] = R10Characteristic.ControlPoint, [R10Uuids.Status] = R10Characteristic.Status,
            [R10Uuids.BatteryLevel] = R10Characteristic.Battery,
        };
        c.Notified += (from, data) => { if (sources.TryGetValue(from, out var source)) Notified?.Invoke(source, data); };
        c.Dropped += _ => Disconnected?.Invoke();

        // The ones that are only logged or shown mustn't end the connection if they can't be had.
        foreach (var optional in new[] { R10Uuids.Measurement, R10Uuids.ControlPoint, R10Uuids.Status, R10Uuids.BatteryLevel })
        {
            if (c.Find(optional) == null) continue;
            try { await c.SubscribeAsync(optional, ct); }
            catch (IOException e) { _log($"Could not subscribe to {sources[optional]}: {e.Message}"); }
        }
        await c.SubscribeAsync(notify.Uuid, ct);
    }

    public async Task<R10DeviceInfo> ReadDeviceInfoAsync() =>
        // A browser refuses to read the serial number (it's on Web Bluetooth's blocklist), so that one comes back null.
        new(await ReadTextAsync(R10Uuids.ModelNumber), await ReadTextAsync(R10Uuids.SerialNumber), await ReadTextAsync(R10Uuids.FirmwareRevision));

    public async Task<int?> ReadBatteryAsync() =>
        await ReadAsync(R10Uuids.BatteryLevel) is { Length: > 0 } b ? b[0] : null;

    public Task WriteAsync(byte[] chunk, CancellationToken ct)
    {
        var c = _connection ?? throw new InvalidOperationException("Not connected.");
        c.Write(_write, chunk, _withResponse);
        return Task.CompletedTask;
    }

    public Task DisconnectAsync()
    {
        _connection?.Close();
        _connection = null;
        return Task.CompletedTask;
    }

    private async Task<byte[]?> ReadAsync(Guid uuid)
    {
        var c = _connection ?? throw new InvalidOperationException("Not connected.");
        return c.Find(uuid) == null ? null : await c.ReadAsync(uuid, CancellationToken.None);
    }

    private async Task<string?> ReadTextAsync(Guid uuid) =>
        await ReadAsync(uuid) is { } b ? Encoding.UTF8.GetString(b).TrimEnd('\0', ' ', '\r', '\n') : null;
}
