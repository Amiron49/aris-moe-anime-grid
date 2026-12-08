using Aris.Moe.Anime.Grid.Core.Grid;
using Aris.Moe.Anime.Grid.Core.Grid.Restriction;
using Microsoft.Extensions.DependencyInjection;

namespace Aris.Moe.Anime.Grid.Core.Tests;

public class ServiceCollectionExtensionsTests
{
    [Test]
    public async Task AddAnimeRestrictionSerializers_RegistersAllSerializers()
    {
        var services = new ServiceCollection();
        services.AddAnimeRestrictionSerializers();
        
        var serviceProvider = services.BuildServiceProvider();
        var serializers = serviceProvider.GetServices<IAnimeRestrictionSerializer>().ToList();
        
        await Assert.That(serializers).IsNotEmpty();
        
        string[] expectedRestrictions = ["Format", "Tag", "Studio", "ReleaseDecade", "Score", "Top", "BasedOn", "Popular"];
        
        foreach (var name in expectedRestrictions)
        {
            await Assert.That(serializers.Any(s => s.For.Name == name)).IsTrue();
        }

        var aggregator = serviceProvider.GetService<AnimeRestrictionSerializer>();
        await Assert.That(aggregator).IsNotNull();
    }

    [Test]
    public async Task AddAnimeRestrictionSerializers_RegistersAllValueProviders()
    {
        var services = new ServiceCollection();
        services.AddAnimeRestrictionSerializers();
        
        var serviceProvider = services.BuildServiceProvider();
        var rangeProviders = serviceProvider.GetServices<IRestrictionRangeValueProvider>().ToList();
        var specificProviders = serviceProvider.GetServices<IRestrictionSpecificValueProvider>().ToList();
        
        await Assert.That(rangeProviders.Count + specificProviders.Count).IsGreaterThan(0);
        
        string[] expectedRestrictions = ["Format", "Tag", "Studio", "ReleaseDecade", "Score", "Top", "BasedOn", "Popular"];
        
        foreach (var name in expectedRestrictions)
        {
            var hasProvider = rangeProviders.Any(p => p.RestrictionDefinition.Name == name) || 
                              specificProviders.Any(p => p.RestrictionDefinition.Name == name);
            await Assert.That(hasProvider).IsTrue();
        }
    }
}
