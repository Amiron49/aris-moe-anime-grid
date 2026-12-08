using System.Security.Claims;
using Aris.Moe.Anime.Grid.Auth;
using Aris.Moe.Anime.Grid.DataAccess;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Aris.Moe.Anime.Grid.Services;

/// <summary>
/// Keeps the admin role in an account's cookie in step with <c>Players.IsAdmin</c>, so promoting or demoting someone
/// takes effect within a minute instead of at their next sign-in. The flag is cached per player for a minute.
/// </summary>
public class AdminRoles(IMemoryCache cache)
{
    public static readonly TimeSpan CacheFor = TimeSpan.FromMinutes(1);

    private static string Key(Guid id) => $"player-admin:{id}";

    public void Forget(Guid id) => cache.Remove(Key(id));

    /// <summary>
    /// Records the flag just read at sign-in, so an older cached value can't take the role away again.
    /// </summary>
    public void Remember(Guid id, bool isAdmin) =>
        cache.Set(Key(id), isAdmin, new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = CacheFor, Size = 1 });

    /// <summary>
    /// Cookie validation: replaces the principal when its admin role no longer matches the database.
    /// </summary>
    public static async Task Validate(CookieValidatePrincipalContext context)
    {
        var principal = context.Principal;
        if (principal?.HasClaim(c => c.Type == PlayerIdentity.AccountClaim) != true ||
            !Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id))
            return;

        var services = context.HttpContext.RequestServices;
        var cache = services.GetRequiredService<IMemoryCache>();
        if (!cache.TryGetValue(Key(id), out bool isAdmin))
        {
            var db = services.GetRequiredService<GridDbContext>();
            isAdmin = await db.Players.AsNoTracking().AnyAsync(p => p.Id == id && p.IsAdmin);
            cache.Set(Key(id), isAdmin, new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = CacheFor, Size = 1 });
        }

        if (principal.IsInRole(AdminKey.Role) == isAdmin)
            return;

        var claims = principal.Claims.Where(c => !(c.Type == ClaimTypes.Role && c.Value == AdminKey.Role)).ToList();
        if (isAdmin)
            claims.Add(new Claim(ClaimTypes.Role, AdminKey.Role));
        context.ReplacePrincipal(new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme)));
        context.ShouldRenew = true;
    }
}
