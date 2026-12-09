using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OAuth;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.Auth;

/// <summary>
/// Client credentials of one OAuth provider. The provider is off while either value is empty.
/// </summary>
public class ExternalLoginClient
{
    public string ClientId { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(ClientSecret);
}

/// <summary>
/// The external login providers that are configured, by scheme name.
/// </summary>
public record ExternalLoginProviders(IReadOnlyList<string> Names)
{
    public bool Contains(string name) => Names.Contains(name, StringComparer.Ordinal);
}

public static class ExternalLogins
{
    public const string AniList = "AniList";
    public const string MyAnimeList = "MyAnimeList";

    /// <summary>
    /// Holds the result of an OAuth login for the few seconds until <c>/auth/external/complete</c> reads it.
    /// </summary>
    public const string Scheme = "External";

    public const string NameClaim = "external_name";

    /// <summary>
    /// The authentication property that carries the provider name through the OAuth round trip.
    /// </summary>
    public const string ProviderItem = "provider";

    /// <summary>
    /// The authentication property that carries where to go after the login, if not the account page.
    /// </summary>
    public const string ReturnUrlItem = "returnUrl";

    /// <summary>
    /// Adds AniList (OAuth2 authorization code) and MyAnimeList (OAuth2 with PKCE) logins, each only when its
    /// <c>Accounts:{Provider}:ClientId</c> and <c>ClientSecret</c> are set. The redirect URLs to register are
    /// <c>/signin-anilist</c> and <c>/signin-myanimelist</c>.
    /// </summary>
    public static IServiceCollection AddExternalLogins(this IServiceCollection services, IConfiguration configuration)
    {
        var auth = services.AddAuthentication()
            .AddCookie(Scheme, o =>
            {
                o.Cookie.Name = "ag_external";
                o.Cookie.HttpOnly = true;
                o.Cookie.SameSite = SameSiteMode.Lax;
                o.ExpireTimeSpan = TimeSpan.FromMinutes(5);
            });

        var names = new List<string>();

        var aniList = configuration.GetSection($"Accounts:{AniList}").Get<ExternalLoginClient>() ?? new();
        if (aniList.IsConfigured)
        {
            names.Add(AniList);
            auth.AddOAuth(AniList, o =>
            {
                Configure(o, aniList, "/signin-anilist");
                o.AuthorizationEndpoint = "https://anilist.co/api/v2/oauth/authorize";
                o.TokenEndpoint = "https://anilist.co/api/v2/oauth/token";
                o.Events.OnCreatingTicket = async ctx =>
                {
                    using var request = new HttpRequestMessage(HttpMethod.Post, "https://graphql.anilist.co");
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ctx.AccessToken);
                    request.Content = JsonContent.Create(new { query = "query { Viewer { id name } }" });
                    using var response = await ctx.Backchannel.SendAsync(request, ctx.HttpContext.RequestAborted);
                    response.EnsureSuccessStatusCode();
                    using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ctx.HttpContext.RequestAborted));
                    var viewer = json.RootElement.GetProperty("data").GetProperty("Viewer");
                    AddClaims(ctx, viewer.GetProperty("id").GetRawText(), viewer.GetProperty("name").GetString());
                };
            });
        }

        var mal = configuration.GetSection($"Accounts:{MyAnimeList}").Get<ExternalLoginClient>() ?? new();
        if (mal.IsConfigured)
        {
            names.Add(MyAnimeList);
            auth.AddOAuth<OAuthOptions, PlainPkceOAuthHandler>(MyAnimeList, o =>
            {
                Configure(o, mal, "/signin-myanimelist");
                o.AuthorizationEndpoint = "https://myanimelist.net/v1/oauth2/authorize";
                o.TokenEndpoint = "https://myanimelist.net/v1/oauth2/token";
                o.Events.OnCreatingTicket = async ctx =>
                {
                    using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.myanimelist.net/v2/users/@me");
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ctx.AccessToken);
                    using var response = await ctx.Backchannel.SendAsync(request, ctx.HttpContext.RequestAborted);
                    response.EnsureSuccessStatusCode();
                    using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ctx.HttpContext.RequestAborted));
                    AddClaims(ctx, json.RootElement.GetProperty("id").GetRawText(), json.RootElement.GetProperty("name").GetString());
                };
            });
        }

        services.AddSingleton(new ExternalLoginProviders(names));
        return services;
    }

    private static void Configure(OAuthOptions o, ExternalLoginClient client, string callbackPath)
    {
        o.ClientId = client.ClientId;
        o.ClientSecret = client.ClientSecret;
        o.CallbackPath = callbackPath;
        o.SignInScheme = Scheme;
        o.SaveTokens = false;
        // Back to the account page with a message instead of an error page when the user cancels.
        o.Events.OnRemoteFailure = ctx =>
        {
            ctx.Response.Redirect("/account?error=" + Uri.EscapeDataString("The login was cancelled or failed."));
            ctx.HandleResponse();
            return Task.CompletedTask;
        };
    }

    private static void AddClaims(OAuthCreatingTicketContext ctx, string id, string? name)
    {
        ctx.Identity!.AddClaim(new Claim(ClaimTypes.NameIdentifier, id));
        if (!string.IsNullOrWhiteSpace(name))
            ctx.Identity.AddClaim(new Claim(NameClaim, name));
    }
}

/// <summary>
/// MyAnimeList only supports the <c>plain</c> PKCE method, while the built-in handler always uses S256. This handler
/// sends the verifier itself as the challenge; the base handler then sends the stored verifier with the token request.
/// </summary>
public class PlainPkceOAuthHandler(IOptionsMonitor<OAuthOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : OAuthHandler<OAuthOptions>(options, logger, encoder)
{
    protected override string BuildChallengeUrl(AuthenticationProperties properties, string redirectUri)
    {
        // 43 to 128 characters from the unreserved set, as RFC 7636 requires.
        var verifier = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(64));
        properties.Items[OAuthConstants.CodeVerifierKey] = verifier;

        var url = base.BuildChallengeUrl(properties, redirectUri);
        return QueryHelpers.AddQueryString(url, new Dictionary<string, string?>
        {
            [OAuthConstants.CodeChallengeKey] = verifier,
            [OAuthConstants.CodeChallengeMethodKey] = "plain"
        });
    }
}
