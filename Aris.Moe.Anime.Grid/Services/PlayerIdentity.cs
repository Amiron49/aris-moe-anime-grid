using System.Security.Claims;
using Aris.Moe.Anime.Grid.Auth;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Aris.Moe.Anime.Grid.Core.Players;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.Services;

/// <summary>
/// Identifies the player of the current request through the player cookie. The cookie holds the player ID, and for a
/// player who signed in to an account, an account claim and the admin role if they are an admin.
/// </summary>
public class PlayerIdentity(
    IHttpContextAccessor accessor,
    IOptionsMonitor<AdminOptions> adminOptions,
    IPlayerRepository players,
    IMemoryCache cache,
    TimeProvider timeProvider,
    AdminRoles adminRoles,
    NewPlayerGuard newPlayers)
{
    public const string CookieName = "ag_player";
    public const string AccountClaim = "account";

    /// <summary>
    /// <c>LastSeenAt</c> is updated at most this often.
    /// </summary>
    public static readonly TimeSpan TouchInterval = TimeSpan.FromDays(1);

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
    /// The current player ID, issuing a new anonymous player cookie if the request has none. Throws
    /// <see cref="NewPlayerRefusedException"/> when <see cref="NewPlayerGuard"/> turns a new player away.
    /// </summary>
    public async Task<(Guid Id, bool IsNew)> GetOrCreatePlayerId()
    {
        if (CurrentPlayerId is { } existing)
            return (existing, false);

        newPlayers.Admit(Context);

        var id = Guid.NewGuid();
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, id.ToString())],
            CookieAuthenticationDefaults.AuthenticationScheme);
        await Context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity),
            new AuthenticationProperties { IsPersistent = true });

        // Make the new identity visible to the rest of this request.
        Context.User = new ClaimsPrincipal(identity);
        await Touch();
        return (id, true);
    }

    /// <summary>
    /// Records that the current player was seen: creates their row on the first visit and updates
    /// <c>LastSeenAt</c> at most daily. Cached in memory so most requests don't hit the database.
    /// </summary>
    public async Task Touch()
    {
        if (CurrentPlayerId is not { } id)
            return;

        var key = $"player-touched:{id}";
        if (cache.TryGetValue(key, out _))
            return;

        await players.Touch(id, timeProvider.GetUtcNow(), TouchInterval);
        cache.Set(key, true, new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(1), Size = 1 });
    }

    /// <summary>
    /// Forgets the cached touch, for example after the player deleted their data.
    /// </summary>
    public void ForgetTouch(Guid id) => cache.Remove($"player-touched:{id}");

    /// <summary>
    /// Whether the cookie belongs to a signed-in account (as opposed to an anonymous player).
    /// </summary>
    public bool IsSignedIn => Context.User.HasClaim(c => c.Type == AccountClaim);

    /// <summary>
    /// Replaces the player cookie with one for the given account.
    /// </summary>
    public async Task SignIn(Guid accountId, bool isAdmin)
    {
        List<Claim> claims = [new(ClaimTypes.NameIdentifier, accountId.ToString()), new(AccountClaim, "1")];
        if (isAdmin)
            claims.Add(new Claim(ClaimTypes.Role, AdminKey.Role));
        adminRoles.Remember(accountId, isAdmin);

        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        await Context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity),
            new AuthenticationProperties { IsPersistent = true });
        Context.User = new ClaimsPrincipal(identity);
        await Touch();
    }

    public Task SignOut() => Context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);

    /// <summary>
    /// Whether the request comes from a signed-in admin, or carries a valid admin key.
    /// </summary>
    public bool IsAdmin =>
        Context.User.IsInRole(AdminKey.Role) ||
        Context.Request.Headers.TryGetValue(AdminKey.HeaderName, out var provided) &&
        AdminKey.Matches(adminOptions.CurrentValue.ApiKey, provided.ToString());
}
