namespace GrimesGolf.Relay;

/// <summary>
/// Limits for a relay meant for a few friends, not the public: small frames, a handful of lobbies, and lobbies that
/// go away once their host has been gone a while.
/// </summary>
public sealed class RelayOptions
{
    /// <summary>The envelope version a client must speak (see <c>RelayWire</c> in GrimesGolf.Online).</summary>
    public const int Protocol = 1;

    /// <summary>Largest message accepted, bytes.</summary>
    public int MaxFrameBytes { get; set; } = 256 * 1024;
    /// <summary>PCs in a lobby, the host's included.</summary>
    public int MaxPcsPerLobby { get; set; } = 4;
    public int MaxLobbies { get; set; } = 100;
    /// <summary>How long a lobby lasts at most, host there or not.</summary>
    public TimeSpan MaxLobbyAge { get; set; } = TimeSpan.FromHours(12);
    /// <summary>How long a lobby waits for its host to come back.</summary>
    public TimeSpan HostGrace { get; set; } = TimeSpan.FromMinutes(10);
    /// <summary>Lobby creates and joins allowed per IP address in <see cref="JoinWindow"/>.</summary>
    public int JoinsPerWindow { get; set; } = 20;
    public TimeSpan JoinWindow { get; set; } = TimeSpan.FromMinutes(1);
    /// <summary>Messages waiting to go out to one PC before it's dropped as too slow.</summary>
    public int SendQueue { get; set; } = 256;
    /// <summary>A connection that hasn't said create or join by then is closed.</summary>
    public TimeSpan HelloTimeout { get; set; } = TimeSpan.FromSeconds(15);

    /// <summary>
    /// A Cloudflare Realtime TURN key, for the browser-play video where it can't go directly (see
    /// <see cref="TurnServers"/>): its id and its secret. Both empty = no TURN servers.
    /// </summary>
    public string? TurnKeyId { get; set; }
    public string? TurnKeyToken { get; set; }
    public string TurnApi { get; set; } = "https://rtc.live.cloudflare.com";
    /// <summary>How long a name and password for the TURN servers works: longer than a lobby lasts.</summary>
    public TimeSpan TurnLife { get; set; } = TimeSpan.FromHours(24);
    /// <summary>How long the same name and password is given out before a new one is made.</summary>
    public TimeSpan TurnReuse { get; set; } = TimeSpan.FromHours(1);
}
