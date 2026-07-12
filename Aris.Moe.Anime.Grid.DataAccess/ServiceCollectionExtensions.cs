using Aris.Moe.Anime.Grid.Core;
using Aris.Moe.Anime.Grid.Core.Grid;
using Microsoft.Extensions.DependencyInjection;

namespace Aris.Moe.Anime.Grid.DataAccess;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddGridDataAccess(this IServiceCollection services)
    {
        services.AddScoped<IAnimeRepository, AnimeRepository>();
        services.AddScoped<IGridRepository, GridRepository>();
        services.AddScoped<IAnimeGridRepository, AnimeGridRepository>();

        return services;
    }
}
