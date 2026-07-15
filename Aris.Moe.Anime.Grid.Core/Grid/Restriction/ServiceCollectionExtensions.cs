using System.Reflection;
using Microsoft.Extensions.DependencyInjection;

namespace Aris.Moe.Anime.Grid.Core.Grid.Restriction;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Iterates over all <see cref="IAnimeRestriction{TValue,TDefinition,TSelf}"/> in the given assemblies and registers new serializers for their respective classes.
    /// </summary>
    /// <param name="services">The service collection to register the serializers in</param>
    /// <param name="assemblies">Defaults to the core assembly if omitted</param>
    public static IServiceCollection AddAnimeRestrictionSerializers(this IServiceCollection services, params Assembly[]? assemblies)
    {
        if (assemblies == null || assemblies.Length == 0)
            assemblies = [typeof(ServiceCollectionExtensions).Assembly];

        var restrictionInterface = typeof(IAnimeRestriction<,,>);

        var restrictionTypes = assemblies.SelectMany(x => x.GetTypes())
            .Where(t => t is { IsAbstract: false, IsInterface: false })
            .Select(t => new
            {
                Type = t,
                Interface = t.GetInterfaces()
                    .FirstOrDefault(i => i.IsGenericType && i.GetGenericTypeDefinition() == restrictionInterface)
            })
            .Where(x => x.Interface != null);

        foreach (var item in restrictionTypes)
        {
            var args = item.Interface!.GetGenericArguments();
            var tValue = args[0];
            var tDefinition = args[1];
            var tSelf = args[2];

            if (tSelf != item.Type)
                continue;

            var serializerType = typeof(SpecificAnimeRestrictionSerializer<,,>).MakeGenericType(item.Type, tValue, tDefinition);
            services.AddSingleton(typeof(IAnimeRestrictionSerializer), serializerType);
        }

        services.AddSingleton<AnimeRestrictionSerializer>();

        services.AddAnimeRestrictionValueProviders(assemblies);

        return services;
    }

    public static IServiceCollection AddAnimeRestrictionValueProviders(this IServiceCollection services, params Assembly[]? assemblies)
    {
        if (assemblies == null || assemblies.Length == 0)
            assemblies = [typeof(ServiceCollectionExtensions).Assembly];

        var rangeProviderInterface = typeof(IRestrictionRangeValueProvider);
        var specificProviderInterface = typeof(IRestrictionSpecificValueProvider);

        var providerTypes = assemblies.SelectMany(x => x.GetTypes())
            .Where(t => t is { IsAbstract: false, IsInterface: false })
            .Where(t => rangeProviderInterface.IsAssignableFrom(t) || specificProviderInterface.IsAssignableFrom(t));

        foreach (var type in providerTypes)
        {
            if (rangeProviderInterface.IsAssignableFrom(type))
                services.AddSingleton(rangeProviderInterface, type);

            if (specificProviderInterface.IsAssignableFrom(type))
                services.AddSingleton(specificProviderInterface, type);
        }

        return services;
    }
}