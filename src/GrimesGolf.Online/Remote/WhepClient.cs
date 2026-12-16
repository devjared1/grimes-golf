using System.Net.Http.Headers;
using System.Text;

namespace GrimesGolf.Online.Remote;

/// <summary>
/// The game's side of the video handshake (docs/browser-play-plan.md, B4): a page's WebRTC offer, which came through
/// the relay, is given to the video server on this PC (MediaMTX's WHEP address on 127.0.0.1) and its answer taken
/// back. So the video server is never opened to the network: only the video itself leaves the PC.
/// </summary>
public sealed class WhepClient : IDisposable
{
    private readonly HttpClient _http;
    private readonly Uri _address;

    /// <param name="address">Where the video server takes offers, like <c>http://127.0.0.1:8889/game/whep</c>.</param>
    public WhepClient(Uri address, HttpMessageHandler? handler = null)
    {
        _address = address;
        _http = handler == null ? new HttpClient() : new HttpClient(handler);
        _http.Timeout = TimeSpan.FromSeconds(15);
    }

    /// <summary>The answer to <paramref name="offerSdp"/>. Throws if the server has no stream or refuses.</summary>
    public async Task<string> OfferAsync(string offerSdp, CancellationToken ct)
    {
        using var content = new StringContent(offerSdp, Encoding.UTF8);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/sdp");
        using var response = await _http.PostAsync(_address, content, ct);
        string body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
            throw new IOException($"The video server answered {(int)response.StatusCode}: {(body.Length > 200 ? body[..200] : body)}");
        if (!body.StartsWith("v=")) throw new IOException("The video server's answer wasn't a session description.");
        return body;
    }

    public void Dispose() => _http.Dispose();
}
