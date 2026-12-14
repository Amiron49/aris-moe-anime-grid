using Aris.Moe.Anime.Grid.Core;
using Aris.Moe.Anime.Grid.Core.Daily;
using Aris.Moe.Anime.Grid.Core.Grid;
using Aris.Moe.Anime.Grid.Core.Nerfs;
using Aris.Moe.Anime.Grid.Core.Players;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Aris.Moe.Anime.Grid.DataAccess;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddGridDataAccess(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        // The context's model includes the passkey table only with Identity schema version 3.
        services.Configure<IdentityOptions>(o => o.Stores.SchemaVersion = IdentitySchema.Version);
        services.AddScoped<IGridRepository, GridRepository>();
        services.AddScoped<IAnimeGridRepository, AnimeGridRepository>();
        services.AddScoped<IPlayerRepository, PlayerRepository>();
        services.AddScoped<ILeaderboardRepository, LeaderboardRepository>();
        services.TryAddSingleton<LaunchCutoffCache>();
        services.AddScoped<ILaunchCutoff, LaunchCutoffStore>();
        services.AddScoped<IRestrictionNerfs, RestrictionNerfStore>();

        return services;
    }
}
