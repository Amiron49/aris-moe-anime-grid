using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.Auth;

/// <summary>
/// Grants the admin role to requests that carry the configured <c>X-Admin-Key</c>. Until passkey logins exist this is the
/// only way to reach the admin endpoints.
/// </summary>
public class AdminKeyAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IOptionsMonitor<AdminOptions> adminOptions)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "AdminKey";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(AdminKey.HeaderName, out var provided))
            return Task.FromResult(AuthenticateResult.NoResult());

        if (!AdminKey.Matches(adminOptions.CurrentValue.ApiKey, provided.ToString()))
            return Task.FromResult(AuthenticateResult.Fail("Invalid admin key."));

        var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, "admin"), new Claim(ClaimTypes.Role, AdminKey.Role)], SchemeName);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
    }
}
