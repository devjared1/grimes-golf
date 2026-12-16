using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace GrimesGolf.Relay;

/// <summary>
/// TURN servers for the browser-play video (docs/browser-play-plan.md): where a friend's network can't reach the
/// host's PC directly, the video goes through one. They are Cloudflare's (Realtime TURN), which takes a short-lived
/// name and password made here with the key in <see cref="RelayOptions.TurnKeyId"/> and
/// <see cref="RelayOptions.TurnKeyToken"/>; the key itself never leaves the relay. With no key there are none, and
/// the video is direct or not at all.
/// <para>
/// One name and password is shared by everyone who asks within <see cref="RelayOptions.TurnReuse"/>, so the relay
/// asks Cloudflare at most once in that time however many pages ask it.
/// </para>
/// </summary>
public sealed class TurnServers(RelayOptions options, IHttpClientFactory http, TimeProvider time, ILogger<TurnServers> log)
{
    /// <summary>The named <see cref="HttpClient"/> the requests go out on.</summary>
    public const string Client = "turn";
    private const string None = "{\"iceServers\":[]}";

    private readonly SemaphoreSlim _gate = new(1, 1);
    private string _json = None;
    private DateTimeOffset? _goodUntil;

    public bool Configured => options.TurnKeyId is { Length: > 0 } && options.TurnKeyToken is { Length: > 0 };

    /// <summary><c>{"iceServers": [...]}</c>, as a browser's <c>RTCPeerConnection</c> takes it (an empty list when there are none).</summary>
    public async Task<string> IceServersAsync(CancellationToken ct)
    {
        if (!Configured) return None;
        if (time.GetUtcNow() < _goodUntil) return _json;
        await _gate.WaitAsync(ct);
        try
        {
            var now = time.GetUtcNow();
            if (now < _goodUntil) return _json;
            try
            {
                _json = await AskAsync(ct);
                _goodUntil = now + options.TurnReuse;
            }
            catch (Exception e) when (e is HttpRequestException or JsonException or InvalidOperationException or KeyNotFoundException or TaskCanceledException && !ct.IsCancellationRequested)
            {
                // Not asked again at once: a page tries the video every few seconds while it has none.
                log.LogWarning("TURN servers: {Problem}", e.Message);
                _json = None;
                _goodUntil = now + TimeSpan.FromSeconds(30);
            }
            return _json;
        }
        finally { _gate.Release(); }
    }

    private async Task<string> AskAsync(CancellationToken ct)
    {
        using var client = http.CreateClient(Client);
        client.Timeout = TimeSpan.FromSeconds(8);
        using var ask = new HttpRequestMessage(HttpMethod.Post,
            $"{options.TurnApi.TrimEnd('/')}/v1/turn/keys/{Uri.EscapeDataString(options.TurnKeyId!)}/credentials/generate-ice-servers");
        ask.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.TurnKeyToken);
        ask.Content = new StringContent($"{{\"ttl\":{(long)options.TurnLife.TotalSeconds}}}", Encoding.UTF8, "application/json");
        using var answer = await client.SendAsync(ask, ct);
        if (!answer.IsSuccessStatusCode) throw new HttpRequestException($"the TURN service answered {(int)answer.StatusCode}");
        using var doc = JsonDocument.Parse(await answer.Content.ReadAsStringAsync(ct));

        // Passed on as given, but for the servers with no password (STUN: the game gives the page one already) and
        // addresses on port 53, which browsers refuse and then wait on.
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            w.WriteStartArray("iceServers");
            foreach (var server in doc.RootElement.GetProperty("iceServers").EnumerateArray())
            {
                if (!server.TryGetProperty("credential", out var password) || !server.TryGetProperty("username", out var user)) continue;
                var urls = server.GetProperty("urls");
                var kept = (urls.ValueKind == JsonValueKind.Array ? urls.EnumerateArray().Select(u => u.GetString()) : [urls.GetString()])
                    .Where(u => u != null && !u.Split('?')[0].EndsWith(":53")).ToList();
                if (kept.Count == 0) continue;
                w.WriteStartObject();
                w.WriteStartArray("urls");
                foreach (string? u in kept) w.WriteStringValue(u);
                w.WriteEndArray();
                w.WriteString("username", user.GetString());
                w.WriteString("credential", password.GetString());
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }
}
