using System.Net;
using System.Text.Json;
using Aris.Moe.Anime.Grid.RateLimiting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Aris.Moe.Anime.Grid.Tests;

public class RateLimitingTests
{
    private const string Proxy = "10.0.0.5";

    /// <summary>
    /// Every request arrives from the reverse proxy at <see cref="Proxy"/>; the client's address is in X-Forwarded-For.
    /// </summary>
    private sealed class FromProxy : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                context.Connection.RemoteIpAddress = IPAddress.Parse(Proxy);
                return nextMiddleware(context);
            });
            next(app);
        };
    }

    private static TestApp App(int searches = 3, int perPlayer = 1000, int perIp = 1000) => new(settings: new Dictionary<string, string>
    {
        ["RateLimiting:Enabled"] = "true",
        ["RateLimiting:SearchesPerMinute"] = searches.ToString(),
        ["RateLimiting:RequestsPerMinute"] = perPlayer.ToString(),
        ["RateLimiting:RequestsPerMinutePerIp"] = perIp.ToString(),
        ["ReverseProxy:KnownProxies:0"] = Proxy
    }, services: s => s.AddSingleton<IStartupFilter, FromProxy>());

    private static HttpClient Client(TestApp app, string ip, bool cookies = true)
    {
        var client = app.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = cookies });
        client.DefaultRequestHeaders.Add("X-Forwarded-For", ip);
        return client;
    }

    /// <summary>
    /// The status codes of <paramref name="times"/> searches, as "200 200 429".
    /// </summary>
    private static async Task<string> Search(HttpClient client, int times)
    {
        var codes = new List<int>();
        for (var i = 0; i < times; i++)
            codes.Add((int)(await client.GetAsync("/anime/search?q=test")).StatusCode);
        return string.Join(' ', codes);
    }

    [Test]
    public async Task Players_HaveTheirOwnBucket_EvenOnTheSameAddress()
    {
        await using var app = App();
        var mei = Client(app, "203.0.113.7");
        var ren = Client(app, "203.0.113.7");
        await mei.GetAsync("/DailyAnimeGrid");
        await ren.GetAsync("/DailyAnimeGrid");

        await Assert.That(await Search(mei, 4)).IsEqualTo("200 200 200 429");
        await Assert.That(await Search(ren, 3)).IsEqualTo("200 200 200");
    }

    [Test]
    public async Task WithoutACookie_RequestsAreBucketedByTheForwardedAddress()
    {
        await using var app = App();
        var first = Client(app, "203.0.113.7", cookies: false);
        var sameAddress = Client(app, "203.0.113.7", cookies: false);
        var otherAddress = Client(app, "198.51.100.9", cookies: false);

        await Assert.That(await Search(first, 2)).IsEqualTo("200 200");
        await Assert.That(await Search(sameAddress, 2)).IsEqualTo("200 429");
        await Assert.That(await Search(otherAddress, 3)).IsEqualTo("200 200 200");
    }

    [Test]
    public async Task ForwardedHeaders_FromUntrustedAddresses_AreIgnored()
    {
        await using var app = new TestApp(settings: new Dictionary<string, string>
        {
            ["RateLimiting:Enabled"] = "true",
            ["RateLimiting:SearchesPerMinute"] = "3",
            // As compose.yaml passes it when REVERSE_PROXY_NETWORK isn't set.
            ["ReverseProxy:KnownNetworks:0"] = ""
        }, services: s => s.AddSingleton<IStartupFilter, FromProxy>());

        // No proxy is configured, so a client can't get a fresh bucket by making up X-Forwarded-For.
        var codes = new List<string>();
        for (var i = 0; i < 4; i++)
            codes.Add(await Search(Client(app, $"203.0.113.{i}", cookies: false), 1));
        await Assert.That(string.Join(' ', codes)).IsEqualTo("200 200 200 429");
    }

    [Test]
    public async Task DroppingTheCookie_DoesNotGetAroundTheAddressLimit()
    {
        await using var app = App(searches: 100, perIp: 10);
        var codes = new List<string>();
        for (var i = 0; i < 6; i++)
        {
            // A fresh guest player every time, all from one address: two requests each.
            var client = Client(app, "203.0.113.7");
            await client.GetAsync("/DailyAnimeGrid");
            codes.Add(await Search(client, 1));
        }

        await Assert.That(string.Join(' ', codes)).IsEqualTo("200 200 200 200 200 429");
    }

    [Test]
    public async Task Rejections_SayWhenToRetry()
    {
        await using var app = App(searches: 1);
        var client = Client(app, "203.0.113.7");
        await client.GetAsync("/anime/search?q=test");
        var response = await client.GetAsync("/anime/search?q=test");

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.TooManyRequests);
        await Assert.That(int.Parse(response.Headers.RetryAfter!.ToString())).IsGreaterThan(0);
        await Assert.That(response.Content.Headers.ContentType!.MediaType).IsEqualTo("application/problem+json");
        var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        await Assert.That(body.GetProperty("status").GetInt32()).IsEqualTo(429);
    }

    [Test]
    public async Task HealthChecks_AreNotLimited()
    {
        await using var app = App(perPlayer: 2, perIp: 2);
        var client = Client(app, "203.0.113.7", cookies: false);
        for (var i = 0; i < 5; i++)
            await Assert.That((await client.GetAsync("/health")).StatusCode).IsNotEqualTo(HttpStatusCode.TooManyRequests);
    }

    [Test]
    [Arguments("203.0.113.7", "203.0.113.7")]
    [Arguments("::ffff:203.0.113.7", "203.0.113.7")]
    [Arguments("2001:db8:1:2:aaaa:bbbb:cccc:dddd", "2001:db8:1:2::/64")]
    public async Task ClientAddress_GroupsIPv6ByPrefix(string address, string expected)
    {
        await Assert.That(RateLimits.ClientAddress(IPAddress.Parse(address))).IsEqualTo(expected);
    }
}
