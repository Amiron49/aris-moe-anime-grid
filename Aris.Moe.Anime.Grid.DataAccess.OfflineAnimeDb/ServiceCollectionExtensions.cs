using Aris.Moe.Anime.Grid.Core;
using Microsoft.Extensions.DependencyInjection;

namespace Aris.Moe.Anime.Grid.DataAccess.OfflineAnimeDb;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddOfflineAnimeRepository(this IServiceCollection services, Action<OfflineAnimeOptions>? configure = null)
    {
        services.AddOptions<OfflineAnimeOptions>().BindConfiguration("OfflineAnime")
            .Configure(o => configure?.Invoke(o));

        services.AddSingleton<OfflineAnimeRepository>();
        services.AddSingleton<IAnimeRepository>(sp => sp.GetRequiredService<OfflineAnimeRepository>());
        services.AddHttpClient<IOfflineAnimeDatabaseDownloader, OfflineAnimeDatabaseDownloader>();
        services.AddSingleton<IOfflineAnimeDatabaseUpdater, OfflineAnimeDatabaseUpdater>();
        services.AddHostedService<OfflineAnimeDatabaseUpdateService>();
        
        return services;
    }
}
