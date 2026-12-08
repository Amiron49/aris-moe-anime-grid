using Aris.Moe.Anime.Grid.DataAccess;
using Microsoft.AspNetCore.DataProtection;

namespace Aris.Moe.Anime.Grid.Services;

/// <summary>
/// Data Protection keys encrypt the player cookie (and passkey, OAuth and Discord link tokens). They must survive
/// restarts and redeploys, or every player loses their cookie and with it their history, so they are stored in the
/// database.
/// </summary>
public static class CookieKeys
{
    public const string ApplicationName = "Aris.Moe.Anime.Grid";

    /// <param name="inDatabase">
    /// False for the in-memory SQLite database of development and tests. It shares one connection, which the key
    /// store's background reads would use at the same time as requests; and it's gone on restart anyway, so the keys
    /// then stay in memory too.
    /// </param>
    public static IServiceCollection AddCookieKeys(this IServiceCollection services, bool inDatabase)
    {
        var dataProtection = services.AddDataProtection().SetApplicationName(ApplicationName);
        if (inDatabase)
            dataProtection.PersistKeysToDbContext<GridDbContext>();
        return services;
    }
}
