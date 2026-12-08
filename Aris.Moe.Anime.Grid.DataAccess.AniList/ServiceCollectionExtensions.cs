using Aris.Moe.Anime.Grid.Core.Popularity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Aris.Moe.Anime.Grid.DataAccess.AniList;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the AniList popularity list (top 500 by default, refreshed weekly) as <see cref="IAnimePopularity"/>.
    /// Configuration section: "AniList".
    /// </summary>
    public static IServiceCollection AddAniListPopularity(this IServiceCollection services, Action<AniListOptions>? configure = null)
    {
        services.AddOptions<AniListOptions>().BindConfiguration("AniList")
            .Configure(o => configure?.Invoke(o));

        services.TryAddSingleton(TimeProvider.System);
        // The client lives inside singletons, so rotate pooled connections instead of relying on handler recycling.
        services.AddHttpClient<AniListClient>()
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(15) });
        services.AddSingleton<AniListRateLimiter>();
        services.AddSingleton<AniListPopularityStore>();
        services.AddSingleton<IAnimePopularityLookup, AniListPopularityLookup>();
        services.AddSingleton<IAnimePopularity>(sp => sp.GetRequiredService<AniListPopularityStore>());
        services.AddSingleton<AniListPopularityCache>();
        services.AddTransient<AniListPopularityFetcher>();
        services.AddSingleton<AniListPopularityUpdater>();
        services.AddHostedService<AniListPopularityRefreshService>();

        return services;
    }
}
