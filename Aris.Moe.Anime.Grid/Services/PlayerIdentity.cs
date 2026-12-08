using System.Security.Claims;
using Aris.Moe.Anime.Grid.Auth;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.Services;

/// <summary>
/// Identifies the player of the current request through the anonymous player cookie.
/// </summary>
public class PlayerIdentity(IHttpContextAccessor accessor, IOptionsMonitor<AdminOptions> adminOptions)
{
    public const string CookieName = "ag_player";

    private HttpContext Context => accessor.HttpContext ?? throw new InvalidOperationException("No HTTP request.");

    /// <summary>
    /// The player ID from the cookie, or null if the request has none.
    /// </summary>
    public Guid? CurrentPlayerId
    {
        get
        {
            var claim = Context.User.FindFirst(ClaimTypes.NameIdentifier);
            return claim != null && Guid.TryParse(claim.Value, out var id) ? id : null;
        }
    }

    /// <summary>
    /// The current player ID, issuing a new anonymous player cookie if the request has none.
    /// </summary>
    public async Task<(Guid Id, bool IsNew)> GetOrCreatePlayerId()
    {
        if (CurrentPlayerId is { } existing)
            return (existing, false);

        var id = Guid.NewGuid();
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, id.ToString())],
            CookieAuthenticationDefaults.AuthenticationScheme);
        await Context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity),
            new AuthenticationProperties { IsPersistent = true });

        // Make the new identity visible to the rest of this request.
        Context.User = new ClaimsPrincipal(identity);
        return (id, true);
    }

    public Task SignOut() => Context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);

    /// <summary>
    /// Whether the request carries a valid admin key.
    /// </summary>
    public bool IsAdmin =>
        Context.Request.Headers.TryGetValue(AdminKey.HeaderName, out var provided) &&
        AdminKey.Matches(adminOptions.CurrentValue.ApiKey, provided.ToString());
}
