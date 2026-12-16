using System.Text;
using System.Text.Json;

namespace GrimesGolf.Online.Remote;

/// <summary>A characteristic the page found on the monitor, and what can be done with it.</summary>
/// <param name="Properties">Letters: r read, w write (with response), c write without response, n notify, i indicate.</param>
public sealed record RemoteCharacteristic(Guid Uuid, string Properties)
{
    public bool Can(char what) => Properties.Contains(what);
}

/// <summary>A STUN or TURN server for the video's connection, as a browser's <c>RTCPeerConnection</c> takes it.</summary>
public sealed record RemoteIceServer(string Url, string? Username = null, string? Credential = null);

/// <summary>
/// One message between the game and a browser page (docs/browser-play-plan.md), carried as the <c>data</c> of the
/// relay's <c>send</c>/<c>msg</c>. A JSON object with its type in <c>t</c>; a type uses only the fields it needs.
/// <para>
/// Page to game: <see cref="Hello"/> (who is there), <see cref="Gatt"/> (the monitor connected or dropped),
/// <see cref="Done"/> (the answer to a request), <see cref="Notify"/> (a notification from the monitor).
/// Game to page: <see cref="Connect"/>, <see cref="Disconnect"/>, <see cref="Subscribe"/>, <see cref="Read"/>,
/// <see cref="Write"/>. The page knows nothing of what the bytes mean.
/// </para>
/// <para>
/// And the round: the game says whose turn it is (<see cref="Turn"/>) and anything else worth a line on the page
/// (<see cref="Say"/>); the page sends its buttons (<see cref="Press"/>).
/// </para>
/// <para>
/// And the video of the game's screen: the game says when there is some (<see cref="Video"/>), the page sends a
/// WebRTC offer and gets the answer back (<see cref="Whep"/>, tied together by <see cref="Id"/>). Only this
/// handshake goes through the relay; the video itself goes straight from the game's PC to the browser.
/// </para>
/// Written and read by hand, so it works the same in builds compiled ahead of time.
/// </summary>
public sealed record RemoteMessage(string Type)
{
    public const string Hello = "hello", Gatt = "gatt", Done = "done", Notify = "notify",
                        Connect = "connect", Disconnect = "disconnect", Subscribe = "sub", Read = "read", Write = "write",
                        Press = "press", Turn = "turn", Say = "say", Video = "video", Whep = "whep";

    /// <summary>What ties an answer (<see cref="Done"/>) to its request.</summary>
    public int Id { get; init; }
    /// <summary>
    /// Which connection to the monitor this is about: the game counts them, and the page says which one it is
    /// reporting on, so news of an old connection isn't taken for the new one.
    /// </summary>
    public int Connection { get; init; }
    public string? Name { get; init; }
    /// <summary>
    /// In a hello: the browser's own name for itself, made up once and kept (not the relay's token, which stays a
    /// secret between the page and the relay). The same browser is the same player, whatever number the relay gives it.
    /// </summary>
    public string? Page { get; init; }
    public bool LeftHanded { get; init; }
    /// <summary>"square" or "r10".</summary>
    public string? Monitor { get; init; }
    public bool Connected { get; init; }
    public bool Ok { get; init; }
    public string? Error { get; init; }
    public Guid? Characteristic { get; init; }
    public byte[]? Bytes { get; init; }
    /// <summary>Several writes to one characteristic, in order (an R10 frame's 20-byte chunks).</summary>
    public IReadOnlyList<byte[]>? Chunks { get; init; }
    public bool WithResponse { get; init; }
    public IReadOnlyList<RemoteCharacteristic>? Characteristics { get; init; }
    /// <summary>A button (<see cref="Press"/>): the name of one of the game's commands (<see cref="RemoteCommands"/>).</summary>
    public string? Command { get; init; }
    /// <summary>Who is up (<see cref="Turn"/>); null when no round is being played.</summary>
    public string? Up { get; init; }
    /// <summary>The player on this page is the one up.</summary>
    public bool Yours { get; init; }
    public string? Club { get; init; }
    public int Hole { get; init; }
    /// <summary>The strokes the player up has taken on this hole.</summary>
    public int Strokes { get; init; }
    /// <summary>The game is waiting for the shot (the ball is down and nothing is still flying or rolling).</summary>
    public bool Ready { get; init; }
    /// <summary>A line for the player (<see cref="Say"/>).</summary>
    public string? Text { get; init; }
    /// <summary>There is video to watch (<see cref="Video"/>).</summary>
    public bool On { get; init; }
    /// <summary>The servers the page's video connection should use (<see cref="Video"/>).</summary>
    public IReadOnlyList<RemoteIceServer>? Ice { get; init; }
    /// <summary>A WebRTC session description (<see cref="Whep"/>): the page's offer, or the answer to it.</summary>
    public string? Sdp { get; init; }

    public string ToJson()
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            w.WriteString("t", Type);
            if (Id != 0) w.WriteNumber("id", Id);
            if (Connection != 0) w.WriteNumber("conn", Connection);
            if (Name != null) w.WriteString("name", Name);
            if (Page != null) w.WriteString("page", Page);
            if (LeftHanded) w.WriteBoolean("leftHanded", true);
            if (Monitor != null) w.WriteString("monitor", Monitor);
            if (Connected) w.WriteBoolean("connected", true);
            if (Ok) w.WriteBoolean("ok", true);
            if (Error != null) w.WriteString("error", Error);
            if (Characteristic is { } c) w.WriteString("char", c.ToString());
            if (Bytes != null) w.WriteBase64String("bytes", Bytes);
            if (Chunks != null)
            {
                w.WriteStartArray("chunks");
                foreach (var chunk in Chunks) w.WriteBase64StringValue(chunk);
                w.WriteEndArray();
            }
            if (WithResponse) w.WriteBoolean("withResponse", true);
            if (Characteristics != null)
            {
                w.WriteStartArray("chars");
                foreach (var ch in Characteristics)
                {
                    w.WriteStartObject();
                    w.WriteString("u", ch.Uuid.ToString());
                    w.WriteString("p", ch.Properties);
                    w.WriteEndObject();
                }
                w.WriteEndArray();
            }
            if (Command != null) w.WriteString("command", Command);
            if (Up != null) w.WriteString("up", Up);
            if (Yours) w.WriteBoolean("yours", true);
            if (Club != null) w.WriteString("club", Club);
            if (Hole != 0) w.WriteNumber("hole", Hole);
            if (Strokes != 0) w.WriteNumber("strokes", Strokes);
            if (Ready) w.WriteBoolean("ready", true);
            if (Text != null) w.WriteString("text", Text);
            if (On) w.WriteBoolean("on", true);
            if (Ice != null)
            {
                w.WriteStartArray("ice");
                foreach (var server in Ice)
                {
                    w.WriteStartObject();
                    w.WriteString("urls", server.Url);
                    if (server.Username != null) w.WriteString("username", server.Username);
                    if (server.Credential != null) w.WriteString("credential", server.Credential);
                    w.WriteEndObject();
                }
                w.WriteEndArray();
            }
            if (Sdp != null) w.WriteString("sdp", Sdp);
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    /// <summary>Null for anything that isn't one of these messages: what a page sends is never trusted to be well formed.</summary>
    public static RemoteMessage? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            string? Str(string n) => root.TryGetProperty(n, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
            int Int(string n) => root.TryGetProperty(n, out var p) && p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out int i) ? i : 0;
            bool Bool(string n) => root.TryGetProperty(n, out var p) && p.ValueKind == JsonValueKind.True;
            if (Str("t") is not { } type) return null;

            List<byte[]>? chunks = null;
            if (root.TryGetProperty("chunks", out var cs) && cs.ValueKind == JsonValueKind.Array)
            {
                chunks = new List<byte[]>();
                foreach (var c in cs.EnumerateArray()) chunks.Add(c.GetBytesFromBase64());
            }
            List<RemoteCharacteristic>? chars = null;
            if (root.TryGetProperty("chars", out var list) && list.ValueKind == JsonValueKind.Array)
            {
                chars = new List<RemoteCharacteristic>();
                foreach (var c in list.EnumerateArray())
                    if (c.ValueKind == JsonValueKind.Object && c.TryGetProperty("u", out var u) && Guid.TryParse(u.GetString(), out var uuid))
                        chars.Add(new RemoteCharacteristic(uuid, c.TryGetProperty("p", out var p) ? p.GetString() ?? "" : ""));
            }
            List<RemoteIceServer>? ice = null;
            if (root.TryGetProperty("ice", out var servers) && servers.ValueKind == JsonValueKind.Array)
            {
                ice = new List<RemoteIceServer>();
                foreach (var s in servers.EnumerateArray())
                    if (s.ValueKind == JsonValueKind.Object && s.TryGetProperty("urls", out var url) && url.ValueKind == JsonValueKind.String)
                        ice.Add(new RemoteIceServer(url.GetString()!,
                            s.TryGetProperty("username", out var user) ? user.GetString() : null,
                            s.TryGetProperty("credential", out var pass) ? pass.GetString() : null));
            }
            return new RemoteMessage(type)
            {
                Id = Int("id"), Connection = Int("conn"), Name = Str("name"), Page = Str("page"), LeftHanded = Bool("leftHanded"), Monitor = Str("monitor"),
                Connected = Bool("connected"), Ok = Bool("ok"), Error = Str("error"),
                Characteristic = Guid.TryParse(Str("char"), out var g) ? g : null,
                Bytes = Str("bytes") is { } b ? Convert.FromBase64String(b) : null,
                Chunks = chunks, WithResponse = Bool("withResponse"), Characteristics = chars,
                Command = Str("command"), Up = Str("up"), Yours = Bool("yours"), Club = Str("club"), Hole = Int("hole"),
                Strokes = Int("strokes"), Ready = Bool("ready"), Text = Str("text"),
                On = Bool("on"), Ice = ice, Sdp = Str("sdp"),
            };
        }
        catch (Exception e) when (e is JsonException or FormatException or InvalidOperationException) { return null; }
    }
}

/// <summary>
/// The buttons a page may press, by the names of the game's commands (<c>Main.Command</c>). Anything else a page
/// sends is dropped: the tuner, the demo, restarting a hole, the settings and the replay controls would break the
/// round for everyone watching the one screen.
/// </summary>
public static class RemoteCommands
{
    public static readonly IReadOnlySet<string> Allowed = new HashSet<string>(StringComparer.Ordinal)
    {
        "AimLeft", "AimRight", "AimLeftBig", "AimRightBig", "ClubLonger", "ClubShorter",
        "Mulligan", "Scorecard", "Camera", "Flag", "FlagBack", "LandingView", "Grid", "HeatMap",
    };
}
