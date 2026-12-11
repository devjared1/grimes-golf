namespace GrimesGolf.Core.Square;

/// <summary>
/// A Square's Bluetooth link as the monitor session uses it: the commands and events, and reading who it is.
/// Bluetooth LE on Windows and the iPad, or a browser's Web Bluetooth through the relay (GrimesGolf.Online's remote link).
/// </summary>
public interface ISquareDeviceLink : ISquareLink
{
    /// <summary>Reads serial, hardware and firmware version. Call after <see cref="ISquareLink.ConnectAsync"/>.</summary>
    Task<SquareDeviceInfo> ReadDeviceInfoAsync();
}
