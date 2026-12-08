using Aris.Moe.Anime.Grid.Core.Anime;
using Aris.Moe.Anime.Grid.Core.Grid.Restriction;
using Aris.Moe.Anime.Grid.Core.Search;
using NSubstitute;
using Format = Aris.Moe.Anime.Grid.Core.Anime.Format;

namespace Aris.Moe.Anime.Grid.Core.Tests;

public class TitleNormalizerTests
{
    [Test]
    [Arguments("Sousou no Frieren", "soso no frieren")]
    [Arguments("Sōsō no Frieren", "soso no frieren")]
    [Arguments("SOUSOU  NO   FRIEREN!!", "soso no frieren")]
    [Arguments("Ｆｒｉｅｒｅｎ", "frieren")]
    [Arguments("Pokémon", "pokemon")]
    [Arguments("Shingeki no Kyojin: The Final Season", "shingeki no kyojin the final season")]
    [Arguments("Kyuubi", "kyubi")]
    [Arguments("Kyūbi", "kyubi")]
    [Arguments("Tokyo", "tokyo")]
    [Arguments("Toukyou", "tokyo")]
    [Arguments("Frieren's Journey", "frierens jorney")] // "ou" is folded in English words too; harmless since queries are folded the same way
    [Arguments("葬送のフリーレン", "葬送のフリーレン")]
    [Arguments("", "")]
    public async Task Normalize(string input, string expected)
    {
        await Assert.That(TitleNormalizer.Normalize(input)).IsEqualTo(expected);
    }
}

public class InMemoryAnimeSearchTests
{
    private static AnimeInfo Anime(int id, string title, string[]? synonyms = null, int? popularityRank = null,
        int? top = null, int year = 2020, string[]? tags = null) => new()
    {
        Id = id, Title = title, Synonyms = synonyms ?? [], Year = year, Format = Format.TV, ImageUrl = "",
        Tags = tags ?? [], Studios = [], Relations = [], PopularityRank = popularityRank, Top = top, SourceCount = 5
    };

    private static readonly AnimeInfo[] Pool =
    [
        Anime(1, "Sousou no Frieren", ["Frieren: Beyond Journey's End", "葬送のフリーレン"], popularityRank: 50, top: 1),
        Anime(2, "Sousou no Frieren 2nd Season", ["Frieren: Beyond Journey's End Season 2"], top: 5),
        Anime(3, "Fullmetal Alchemist: Brotherhood", ["Hagane no Renkinjutsushi: Fullmetal Alchemist", "FMA:B"], popularityRank: 3, top: 2),
        Anime(4, "Fullmetal Alchemist", ["Hagane no Renkinjutsushi"], popularityRank: 40, top: 100),
        Anime(5, "Shingeki no Kyojin", ["Attack on Titan"], popularityRank: 1, top: 50),
        Anime(6, "Frieren Fan Recap", top: 9000),
        Anime(7, "Obscure Fullmetal Thing", top: 20000),
    ];

    private static InMemoryAnimeSearch Search(AnimeInfo[]? pool = null)
    {
        var repository = Substitute.For<IAnimeRepository>();
        repository.GetAll().Returns(pool ?? Pool);
        return new InMemoryAnimeSearch(repository);
    }

    [Test]
    public async Task Find_ByRomajiTitle()
    {
        var results = await Search().Find("frieren");

        await Assert.That(results[0].Id).IsEqualTo(1);
        await Assert.That(results.Select(r => r.Id)).Contains(2);
    }

    [Test]
    public async Task Find_ByPrefixOfTitle_WithLongVowelVariant()
    {
        var results = await Search().Find("Sōsō no");

        await Assert.That(results.Take(2).Select(r => r.Id)).IsEquivalentTo([1, 2]);
    }

    [Test]
    public async Task Find_ByEnglishSynonym()
    {
        var results = await Search().Find("attack on titan");

        await Assert.That(results[0].Id).IsEqualTo(5);
    }

    [Test]
    public async Task Find_ByJapaneseSynonym()
    {
        var results = await Search().Find("フリーレン");

        await Assert.That(results[0].Id).IsEqualTo(1);
    }

    [Test]
    public async Task Find_WithTypo()
    {
        var results = await Search().Find("fullmetal brotherhod");

        await Assert.That(results[0].Id).IsEqualTo(3);
    }

    [Test]
    public async Task Find_ExactBeatsPrefix_PopularityBreaksTies()
    {
        var results = await Search().Find("fullmetal alchemist");

        // Exact title first, then the prefix match.
        await Assert.That(results[0].Id).IsEqualTo(4);
        await Assert.That(results[1].Id).IsEqualTo(3);
    }

    [Test]
    public async Task Find_EachAnimeOnlyOnce()
    {
        var results = await Search().Find("frieren");

        await Assert.That(results.Select(r => r.Id).Distinct().Count()).IsEqualTo(results.Length);
    }

    [Test]
    public async Task Find_ShortQuery_ReturnsNothing()
    {
        await Assert.That(await Search().Find("f")).IsEmpty();
        await Assert.That(await Search().Find("  ")).IsEmpty();
    }

    [Test]
    public async Task Find_RespectsMax()
    {
        await Assert.That((await Search().Find("fullmetal", 1)).Length).IsEqualTo(1);
    }

    [Test]
    public async Task Index_IsRebuiltWhenDataIsReloaded()
    {
        var repository = Substitute.For<IAnimeRepository>();
        repository.GetAll().Returns(Pool, [Anime(99, "Brand New Show")]);
        var search = new InMemoryAnimeSearch(repository);

        await Assert.That((await search.Find("brand new")).Length).IsEqualTo(0);
        await Assert.That((await search.Find("brand new"))[0].Id).IsEqualTo(99);
    }

    [Test]
    public async Task PossibleMatches_CountsAnimeMatchingAll()
    {
        var pool = new[]
        {
            Anime(1, "A", year: 2015, tags: ["magic"]),
            Anime(2, "B", year: 2016, tags: ["magic"]),
            Anime(3, "C", year: 2005, tags: ["magic"]),
            Anime(4, "D", year: 2015, tags: ["mecha"])
        };
        var search = Search(pool);

        await Assert.That(await search.PossibleMatches(new ReleaseDecade(2010), new Tag("magic"))).IsEqualTo(2);
        await Assert.That(await search.PossibleMatches(new Tag("magic"))).IsEqualTo(3);
        await Assert.That(await search.PossibleMatches(new Tag("isekai"))).IsEqualTo(0);
    }

    [Test]
    public async Task EditDistance_HandlesTranspositions()
    {
        await Assert.That(EditDistance.Compute("frieren", "freiren")).IsEqualTo(1);
        await Assert.That(EditDistance.Compute("brotherhod", "brotherhood")).IsEqualTo(1);
        await Assert.That(EditDistance.Within("abc", "xyz", 1)).IsFalse();
    }
}
