using Aris.Moe.Anime.Grid.DataAccess.OfflineAnimeDb;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.Core.Tests;

public class OfflineAnimeRepositoryTests
{
    [Test]
    public async Task GetAll_WorksWithExampleFile()
    {
        var options = Options.Create(new OfflineAnimeOptions { FilePath = "example-anime-offline-database.jsonl" });
        var repository = new OfflineAnimeRepository(options);
        
        var animes = await repository.GetAll();
        
        await Assert.That(animes).IsNotEmpty();
        // Check first anime: !NVADE SHOW!
        var first = animes.FirstOrDefault(a => a.Title == "!NVADE SHOW!");
        await Assert.That(first).IsNotNull();
        await Assert.That(first!.Id).IsEqualTo(51478); // MAL ID
        await Assert.That(first.MalId).IsEqualTo(51478);
        await Assert.That(first.AniListId).IsEqualTo(142051);
        await Assert.That(first.Year).IsEqualTo(2020);
        await Assert.That(first.Format).IsEqualTo(Anime.Format.Special);
        await Assert.That(first.Studios).Contains("sanzigen");
        await Assert.That(first.Score).IsNotNull();
    }

    [Test]
    public async Task GetAll_ResolvesRelations()
    {
        var options = Options.Create(new OfflineAnimeOptions { FilePath = "example-anime-offline-database.jsonl" });
        var repository = new OfflineAnimeRepository(options);
        
        var animes = await repository.GetAll();
        
        // !NVADE SHOW! (MAL 51478) is related to BanG Dream! 3rd Season (MAL 37869)
        // Check if 37869 is in the example file
        var bangDream = animes.FirstOrDefault(a => a.Id == 37869);
        if (bangDream != null)
        {
            var nvadeShow = animes.First(a => a.Id == 51478);
            await Assert.That(nvadeShow.Relations).Any(r => r.Related.Id == 37869);
        }
    }

    [Test]
    public async Task GetAll_MapsTagsForBasedOnRestriction()
    {
        var options = Options.Create(new OfflineAnimeOptions { FilePath = "example-anime-offline-database.jsonl" });
        var repository = new OfflineAnimeRepository(options);
        
        var animes = await repository.GetAll();
        
        var eiji = animes.FirstOrDefault(a => a.Title == "\"Eiji\"");
        await Assert.That(eiji!.Tags).Contains("based on a manga");
        
        var eiyuu = animes.FirstOrDefault(a => a.Title == "\"Eiyuu\" Kaitai");
        await Assert.That(eiyuu!.Tags).Contains("based on a light novel");
    }

    [Test]
    public async Task GetAll_CalculatesTopCorrectly()
    {
        var options = Options.Create(new OfflineAnimeOptions { FilePath = "example-anime-offline-database.jsonl" });
        var repository = new OfflineAnimeRepository(options);
        
        var animes = await repository.GetAll();
        
        var ranked = animes.OrderByDescending(a => a.Score ?? 0).ToList();
        
        for (int i = 0; i < ranked.Count; i++)
        {
            await Assert.That(ranked[i].Top).IsEqualTo(i + 1);
        }
    }
}
