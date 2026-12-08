using Aris.Moe.Anime.Grid.Core;
using Aris.Moe.Anime.Grid.Core.Grid;
using Aris.Moe.Anime.Grid.Core.Players;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Aris.Moe.Anime.Grid.DataAccess;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddGridDataAccess(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IGridRepository, GridRepository>();
        services.AddScoped<IAnimeGridRepository, AnimeGridRepository>();
        services.AddScoped<IPlayerRepository, PlayerRepository>();

        return services;
    }
}
