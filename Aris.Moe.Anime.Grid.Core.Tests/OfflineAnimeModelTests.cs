using System.Text.Json;
using Aris.Moe.Anime.Grid.DataAccess.OfflineAnimeDb;

namespace Aris.Moe.Anime.Grid.Core.Tests;

public class OfflineAnimeModelTests
{
    [Test]
    public async Task Deserialize_SingleLine_Works()
    {
        var json = """
        {
          "sources": [
            "https://anilist.co/anime/142051",
            "https://anime-planet.com/anime/raise-a-suilen-nvade-show",
            "https://kitsu.app/anime/47450",
            "https://myanimelist.net/anime/51478"
          ],
          "title": "!NVADE SHOW!",
          "type": "SPECIAL",
          "episodes": 1,
          "status": "FINISHED",
          "animeSeason": {
            "season": "FALL",
            "year": 2020
          },
          "picture": "https://cdn.myanimelist.net/images/anime/1615/149911.jpg",
          "thumbnail": "https://cdn.myanimelist.net/images/anime/1615/149911t.jpg",
          "duration": {
            "value": 120,
            "unit": "SECONDS"
          },
          "synonyms": [],
          "studios": [],
          "producers": [],
          "relatedAnime": [],
          "tags": []
        }
        """;
        
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };
        
        var anime = JsonSerializer.Deserialize<OfflineAnime>(json, options);
        
        await Assert.That(anime).IsNotNull();
        await Assert.That(anime!.Title).IsEqualTo("!NVADE SHOW!");
        await Assert.That(anime.Type).IsEqualTo(AnimeType.SPECIAL);
        await Assert.That(anime.AnimeSeason.Season).IsEqualTo(Season.FALL);
        await Assert.That(anime.AnimeSeason.Year).IsEqualTo(2020);
        await Assert.That(anime.Duration).IsNotNull();
        await Assert.That(anime.Duration!.Value).IsEqualTo(120);
        await Assert.That(anime.Duration!.Unit).IsEqualTo("SECONDS");
        await Assert.That(anime.Sources).Count().IsEqualTo(4);
    }

    [Test]
    public async Task Deserialize_WithScore_Works()
    {
        var json = """
        {
          "sources": ["https://myanimelist.net/anime/51478"],
          "title": "!NVADE SHOW!",
          "type": "SPECIAL",
          "episodes": 1,
          "status": "FINISHED",
          "animeSeason": { "season": "FALL", "year": 2020 },
          "picture": "url",
          "thumbnail": "url",
          "synonyms": [],
          "studios": [],
          "producers": [],
          "relatedAnime": [],
          "tags": [],
          "score": {
            "arithmeticGeometricMean": 5.612192623160071,
            "arithmeticMean": 5.625,
            "median": 5.5
          }
        }
        """;

        var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        var anime = JsonSerializer.Deserialize<OfflineAnime>(json, options);

        await Assert.That(anime!.Score).IsNotNull();
        await Assert.That(anime.Score!.ArithmeticGeometricMean).IsEqualTo(5.612192623160071);
        await Assert.That(anime.Score!.Median).IsEqualTo(5.5);
    }
}
