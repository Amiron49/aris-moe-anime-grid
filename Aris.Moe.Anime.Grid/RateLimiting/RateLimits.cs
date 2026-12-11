using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using IPNetwork = System.Net.IPNetwork;

namespace Aris.Moe.Anime.Grid.RateLimiting;

public class RateLimitingOptions
{
    public const string SectionName = "RateLimiting";

    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Requests per minute for one player (anonymous or signed in), or for one IP address when the request has no
    /// player cookie.
    /// </summary>
    public int RequestsPerMinute { get; set; } = 300;

    /// <summary>
    /// Requests per minute from one IP address, whatever player they come from. Higher than
    /// <see cref="RequestsPerMinute"/> because several players can share an address (a household, a campus), but it
    /// stops one client from getting around the player limit by dropping its cookie.
    /// </summary>
    public int RequestsPerMinutePerIp { get; set; } = 1200;

    /// <summary>
    /// Anime searches per minute for one player or IP. The picker searches as the player types.
    /// </summary>
    public int SearchesPerMinute { get; set; } = 90;

    /// <summary>
    /// Guesses per minute for one player or IP.
    /// </summary>
    public int GuessesPerMinute { get; set; } = 30;

    /// <summary>
    /// Sign-in, account creation and Discord linking requests per minute for one player or IP.
    /// </summary>
    public int AuthPerMinute { get; set; } = 20;

    /// <summary>
    /// New practice grids per minute from one IP address. Making one takes the grid generator for about a second.
    /// </summary>
    public int PracticeGridsPerMinute { get; set; } = 5;
}

/// <summary>
/// Where the app sits behind a reverse proxy, so <c>X-Forwarded-For</c> gives the real client IP. Forwarded headers
/// are only read from the proxies listed here; with none listed they are ignored (ASP.NET Core would otherwise trust
/// any sender when both lists are empty).
/// </summary>
public class ReverseProxyOptions
{
    public const string SectionName = "ReverseProxy";

    /// <summary>
    /// IP addresses of trusted proxies, such as <c>10.0.0.5</c>.
    /// </summary>
    public string[] KnownProxies { get; set; } = [];

    /// <summary>
    /// Networks of trusted proxies in CIDR form, such as <c>172.16.0.0/12</c> for a Docker network.
    /// </summary>
    public string[] KnownNetworks { get; set; } = [];

    public bool Any => Proxies.Any() || Networks.Any();

    // Blank entries come from unset environment variables, such as an empty REVERSE_PROXY_NETWORK in compose.yaml.
    public IEnumerable<IPAddress> Proxies =>
        KnownProxies.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => IPAddress.Parse(p.Trim()));

    public IEnumerable<IPNetwork> Networks =>
        KnownNetworks.Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => IPNetwork.Parse(n.Trim()));
}

/// <summary>
/// Rate limits with ASP.NET Core's rate limiter. Each request counts against its player (the player cookie, which
/// anonymous guests have too) or, without a cookie, its IP address; and also against its IP address with a higher
/// limit. Some endpoints have a tighter limit of their own on top.
/// </summary>
public static class RateLimits
{
    public const string Search = "search";
    public const string Guess = "guess";
    public const string Auth = "auth";
    public const string Practice = "practice";

    public static IServiceCollection AddGridRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<RateLimitingOptions>().BindConfiguration(RateLimitingOptions.SectionName);

        var proxies = configuration.GetSection(ReverseProxyOptions.SectionName).Get<ReverseProxyOptions>() ?? new();
        services.Configure<ForwardedHeadersOptions>(o =>
        {
            o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            // Only the proxies configured here are trusted; the loopback defaults are dropped as well.
            o.KnownProxies.Clear();
            o.KnownIPNetworks.Clear();
            foreach (var proxy in proxies.Proxies)
                o.KnownProxies.Add(proxy);
            foreach (var network in proxies.Networks)
                o.KnownIPNetworks.Add(network);
            // One proxy in front: take the address it saw, not whatever the client put in the header.
            o.ForwardLimit = 1;
        });

        services.Configure<ReverseProxyOptions>(configuration.GetSection(ReverseProxyOptions.SectionName));
        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.OnRejected = OnRejected;
            o.GlobalLimiter = PartitionedRateLimiter.CreateChained(
                PartitionedRateLimiter.Create<HttpContext, string>(c =>
                    Bucket(c, "all", s => s.RequestsPerMinute)),
                PartitionedRateLimiter.Create<HttpContext, string>(c =>
                    Bucket(c, "ip", s => s.RequestsPerMinutePerIp, byIpOnly: true)));
            o.AddPolicy(Search, c => Bucket(c, Search, s => s.SearchesPerMinute));
            o.AddPolicy(Guess, c => Bucket(c, Guess, s => s.GuessesPerMinute));
            o.AddPolicy(Auth, c => Bucket(c, Auth, s => s.AuthPerMinute));
            // By address only, so dropping the player cookie doesn't get around it.
            o.AddPolicy(Practice, c => Bucket(c, Practice, s => s.PracticeGridsPerMinute, byIpOnly: true));
        });
        return services;
    }

    /// <summary>
    /// Reads X-Forwarded-For and X-Forwarded-Proto from the configured proxies. Does nothing when none are configured.
    /// </summary>
    public static IApplicationBuilder UseGridForwardedHeaders(this IApplicationBuilder app)
    {
        var proxies = app.ApplicationServices.GetRequiredService<IOptions<ReverseProxyOptions>>().Value;
        return proxies.Any ? app.UseForwardedHeaders() : app;
    }

    /// <summary>
    /// The bucket a request counts against: its player, or its IP address if it has no player (or
    /// <paramref name="byIpOnly"/>).
    /// </summary>
    public static string PartitionKey(HttpContext context, bool byIpOnly = false)
    {
        if (!byIpOnly && context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value is { } player)
            return "player:" + player;
        return "ip:" + ClientAddress(context.Connection.RemoteIpAddress);
    }

    /// <summary>
    /// The client's address as a bucket name. IPv6 users usually get a whole /64, so the /64 is one client.
    /// </summary>
    public static string ClientAddress(IPAddress? address)
    {
        if (address == null)
            return "unknown";
        if (address.IsIPv4MappedToIPv6)
            address = address.MapToIPv4();
        if (address.AddressFamily != AddressFamily.InterNetworkV6)
            return address.ToString();

        var bytes = address.GetAddressBytes();
        Array.Clear(bytes, 8, 8);
        return new IPAddress(bytes) + "/64";
    }

    private static RateLimitPartition<string> Bucket(HttpContext context, string name,
        Func<RateLimitingOptions, int> permitsPerMinute, bool byIpOnly = false)
    {
        var options = context.RequestServices.GetRequiredService<IOptionsMonitor<RateLimitingOptions>>().CurrentValue;
        if (!options.Enabled || IsExempt(context.Request.Path))
            return RateLimitPartition.GetNoLimiter(string.Empty);

        var permits = Math.Max(1, permitsPerMinute(options));
        return RateLimitPartition.GetTokenBucketLimiter(name + "|" + PartitionKey(context, byIpOnly), _ =>
            new TokenBucketRateLimiterOptions
            {
                // A full minute's worth can be used at once; it refills in six steps over the minute.
                TokenLimit = permits,
                TokensPerPeriod = Math.Max(1, permits / 6),
                ReplenishmentPeriod = TimeSpan.FromSeconds(10),
                QueueLimit = 0,
                AutoReplenishment = true
            });
    }

    /// <summary>
    /// Discord's servers send every interaction from a few addresses and are checked by signature, and the health check
    /// is polled by the host.
    /// </summary>
    private static bool IsExempt(PathString path) =>
        path.StartsWithSegments("/discord/interactions") ||
        path.StartsWithSegments("/discord/events") ||
        path.StartsWithSegments("/health");

    private static async ValueTask OnRejected(OnRejectedContext context, CancellationToken ct)
    {
        var response = context.HttpContext.Response;
        var seconds = 10;
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
            seconds = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds));
        response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);

        await response.WriteAsJsonAsync(new ProblemDetails
        {
            Status = StatusCodes.Status429TooManyRequests,
            Title = "Too many requests.",
            Detail = $"Slow down a little and try again in {seconds} seconds."
        }, options: (System.Text.Json.JsonSerializerOptions?)null, contentType: "application/problem+json", ct);
    }
}
