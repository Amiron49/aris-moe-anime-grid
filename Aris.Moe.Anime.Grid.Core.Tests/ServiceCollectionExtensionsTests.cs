using Aris.Moe.Anime.Grid.Core.Grid;
using Aris.Moe.Anime.Grid.Core.Grid.Restriction;
using Microsoft.Extensions.DependencyInjection;

namespace Aris.Moe.Anime.Grid.Core.Tests;

public class ServiceCollectionExtensionsTests
{
    [Test]
    public async Task AddAnimeRestrictionSerializers_RegistersGenreSerializer()
    {
        var services = new ServiceCollection();
        services.AddAnimeRestrictionSerializers();
        
        var serviceProvider = services.BuildServiceProvider();
        var serializers = serviceProvider.GetServices<IAnimeRestrictionSerializer>().ToList();
        
        await Assert.That(serializers).IsNotEmpty();
        await Assert.That(serializers.Any(s => s.For.Name == "Genre")).IsTrue();
    }
}
