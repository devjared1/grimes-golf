using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using GrimesGolf.Online.Transport;
using GrimesGolf.Relay;
using Xunit;

namespace GrimesGolf.Online.Tests;

/// <summary>The relay's <c>/ice</c>: TURN servers for a lobby's video, from a TURN service that is faked here.</summary>
public sealed class TurnServersTests : IDisposable
{
    /// <summary>Stands in for Cloudflare: counts what it's asked and answers as its documentation says.</summary>
    private sealed class FakeTurnService : HttpMessageHandler
    {
        public int Asked;
        public HttpStatusCode Status = HttpStatusCode.Created;
        public string? LastAddress, LastAuthorization, LastBody;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Asked++;
            LastAddress = request.RequestUri!.ToString();
            LastAuthorization = request.Headers.Authorization?.ToString();
            LastBody = await request.Content!.ReadAsStringAsync(ct);
            return new HttpResponseMessage(Status)
            {
                Content = new StringContent($$"""
                    {"iceServers":[
                      {"urls":["stun:stun.cloudflare.com:3478","stun:stun.cloudflare.com:53"]},
                      {"urls":["turn:turn.cloudflare.com:3478?transport=udp","turn:turn.cloudflare.com:53?transport=udp","turns:turn.cloudflare.com:443?transport=tcp"],
                       "username":"user{{Asked}}","credential":"secret"}]}
                    """, Encoding.UTF8, "application/json"),
            };
        }
    }

    private readonly FakeTimeProvider _time = new(DateTimeOffset.Parse("2026-12-11T12:00:00Z"));
    private readonly FakeTurnService _service = new();
    private readonly List<IDisposable> _cleanup = new();

    private WebApplicationFactory<Program> Relay(bool withKey = true, int joinsPerWindow = 1000)
    {
        var f = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("Relay:JoinsPerWindow", joinsPerWindow.ToString());
            if (withKey)
            {
                b.UseSetting("Relay:TurnKeyId", "key1");
                b.UseSetting("Relay:TurnKeyToken", "token1");
            }
            b.ConfigureTestServices(s =>
            {
                s.AddSingleton<TimeProvider>(_time);
                s.AddHttpClient(TurnServers.Client).ConfigurePrimaryHttpMessageHandler(() => _service);
            });
        });
        _cleanup.Add(f);
        return f;
    }

    /// <summary>Opens a lobby as the game would, and gives its code.</summary>
    private async Task<string> Lobby(WebApplicationFactory<Program> relay)
    {
        var host = new RelayClient(ct => relay.Server.CreateWebSocketClient().ConnectAsync(new Uri("ws://localhost/ws"), ct),
                                   RelayRole.Host, null, Guid.NewGuid().ToString("N"));
        var events = new Recorder(host);
        _cleanup.Add(host);
        host.Start();
        return (await events.WaitFor<LinkEvent.Opened>()).Code;
    }

    [Fact]
    public async Task APageInALobbyIsGivenTheTurnServers()
    {
        var relay = Relay();
        string code = await Lobby(relay);
        using var page = relay.CreateClient();

        var answer = await page.GetAsync($"/ice?code={code.ToLowerInvariant()}");
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        Assert.True(answer.Headers.CacheControl!.NoStore);
        using var doc = JsonDocument.Parse(await answer.Content.ReadAsStringAsync());
        // Only the server with a password, without its port 53 address.
        var server = Assert.Single(doc.RootElement.GetProperty("iceServers").EnumerateArray());
        Assert.Equal(new[] { "turn:turn.cloudflare.com:3478?transport=udp", "turns:turn.cloudflare.com:443?transport=tcp" },
                     server.GetProperty("urls").EnumerateArray().Select(u => u.GetString()));
        Assert.Equal("user1", server.GetProperty("username").GetString());
        Assert.Equal("secret", server.GetProperty("credential").GetString());

        Assert.Equal("https://rtc.live.cloudflare.com/v1/turn/keys/key1/credentials/generate-ice-servers", _service.LastAddress);
        Assert.Equal("Bearer token1", _service.LastAuthorization);
        Assert.Equal("{\"ttl\":86400}", _service.LastBody);
    }

    [Fact]
    public async Task TheServiceIsAskedOnceAnHour()
    {
        var relay = Relay();
        string code = await Lobby(relay);
        using var page = relay.CreateClient();

        string first = await page.GetStringAsync($"/ice?code={code}");
        Assert.Equal(first, await page.GetStringAsync($"/ice?code={code}"));
        Assert.Equal(1, _service.Asked);

        _time.Advance(TimeSpan.FromMinutes(61));
        Assert.Contains("user2", await page.GetStringAsync($"/ice?code={code}"));
        Assert.Equal(2, _service.Asked);
    }

    [Fact]
    public async Task NoLobbyNoServers()
    {
        var relay = Relay();
        using var page = relay.CreateClient();
        Assert.Equal(HttpStatusCode.NotFound, (await page.GetAsync("/ice?code=ZZZZZ")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await page.GetAsync("/ice")).StatusCode);
        Assert.Equal(0, _service.Asked);
    }

    [Fact]
    public async Task GuessingCodesIsLimitedLikeJoining()
    {
        var relay = Relay(joinsPerWindow: 3);
        using var page = relay.CreateClient();
        for (int i = 0; i < 3; i++) Assert.Equal(HttpStatusCode.NotFound, (await page.GetAsync("/ice?code=ZZZZZ")).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await page.GetAsync("/ice?code=ZZZZZ")).StatusCode);
    }

    [Fact]
    public async Task WithNoKeyThereAreNone()
    {
        var relay = Relay(withKey: false);
        string code = await Lobby(relay);
        using var page = relay.CreateClient();
        Assert.Equal("{\"iceServers\":[]}", await page.GetStringAsync($"/ice?code={code}"));
        Assert.Equal(0, _service.Asked);
    }

    [Fact]
    public async Task AServiceThatFailsGivesNoneAndIsAskedAgainLater()
    {
        var relay = Relay();
        string code = await Lobby(relay);
        using var page = relay.CreateClient();

        _service.Status = HttpStatusCode.Unauthorized;
        Assert.Equal("{\"iceServers\":[]}", await page.GetStringAsync($"/ice?code={code}"));
        Assert.Equal("{\"iceServers\":[]}", await page.GetStringAsync($"/ice?code={code}"));
        Assert.Equal(1, _service.Asked);

        _service.Status = HttpStatusCode.Created;
        _time.Advance(TimeSpan.FromSeconds(31));
        Assert.Contains("turn.cloudflare.com", await page.GetStringAsync($"/ice?code={code}"));
    }

    public void Dispose()
    {
        foreach (var c in Enumerable.Reverse(_cleanup)) c.Dispose();
    }
}
