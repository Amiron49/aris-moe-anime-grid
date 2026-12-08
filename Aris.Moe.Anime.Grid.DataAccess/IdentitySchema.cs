using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Aris.Moe.Anime.Grid.DataAccess;

public static class IdentitySchema
{
    public static readonly Version Version = IdentitySchemaVersions.Version3;

    /// <summary>
    /// For contexts built outside the app (design-time factories, tests): gives Identity the options it reads the
    /// schema version from, so the passkey table is part of the model.
    /// </summary>
    public static DbContextOptionsBuilder UseIdentitySchema(this DbContextOptionsBuilder builder)
    {
        var services = new ServiceCollection()
            .Configure<IdentityOptions>(o => o.Stores.SchemaVersion = Version)
            .BuildServiceProvider();
        return builder.UseApplicationServiceProvider(services);
    }
}
