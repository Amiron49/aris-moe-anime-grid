using System.Globalization;
using System.Text.Json.Nodes;
using Aris.Moe.Anime.Grid.Core.Anime;
using Aris.Moe.Anime.Grid.Core.Grid;
using Aris.Moe.Anime.Grid.Core.Grid.Restriction;
using Microsoft.Extensions.DependencyInjection;
using Format = Aris.Moe.Anime.Grid.Core.Grid.Restriction.Format;

namespace Aris.Moe.Anime.Grid.Core.Tests;

public class RestrictionTests
{
    private readonly AnimeInfo _testAnime = new()
    {
        Id = 1,
        Title = "Test",
        Synonyms = [],
        Year = 2024,
        Format = Anime.Format.TV,
        ImageUrl = "",
        Score = 8.5,
        Top = 10,
        Tags = ["Magic", "Cyberpunk", "Action", "Adventure", "Original Work"],
        Studios = ["Bones"],
        Relations = []
    };

    [Test]
    public async Task FormatRestriction_MatchesCorrectly()
    {
        var restriction = new Format(Anime.Format.TV);
        await Assert.That(restriction.Matches(_testAnime)).IsTrue();

        var wrongRestriction = new Format(Anime.Format.Movie);
        await Assert.That(wrongRestriction.Matches(_testAnime)).IsFalse();
    }

    [Test]
    public async Task TagRestriction_MatchesCorrectly()
    {
        var restriction = new Tag("Magic");
        await Assert.That(restriction.Matches(_testAnime)).IsTrue();

        var caseInsensitiveRestriction = new Tag("magic");
        await Assert.That(caseInsensitiveRestriction.Matches(_testAnime)).IsTrue();

        var wrongRestriction = new Tag("Sci-Fi");
        await Assert.That(wrongRestriction.Matches(_testAnime)).IsFalse();
    }

    [Test]
    public async Task StudioRestriction_MatchesCorrectly()
    {
        var restriction = new Studio("Bones");
        await Assert.That(restriction.Matches(_testAnime)).IsTrue();

        var wrongRestriction = new Studio("Deen");
        await Assert.That(wrongRestriction.Matches(_testAnime)).IsFalse();
    }

    [Test]
    public async Task ReleaseDecadeRestriction_MatchesCorrectly()
    {
        var restriction = new ReleaseDecade(2020);
        await Assert.That(restriction.Matches(_testAnime)).IsTrue();

        var edgeStart = new ReleaseDecade(2020);
        var anime2020 = new AnimeInfo
        {
            Id = 2, Title = "", Synonyms = [], Year = 2020, Format = Anime.Format.TV,
            ImageUrl = "", Tags = [], Studios = [], Relations = []
        };
        await Assert.That(restriction.Matches(anime2020)).IsTrue();

        var edgeEnd = new AnimeInfo
        {
            Id = 3, Title = "", Synonyms = [], Year = 2029, Format = Anime.Format.TV,
            ImageUrl = "", Tags = [], Studios = [], Relations = []
        };
        await Assert.That(restriction.Matches(edgeEnd)).IsTrue();

        var nextDecade = new AnimeInfo
        {
            Id = 4, Title = "", Synonyms = [], Year = 2030, Format = Anime.Format.TV,
            ImageUrl = "", Tags = [], Studios = [], Relations = []
        };
        await Assert.That(restriction.Matches(nextDecade)).IsFalse();

        var prevDecade = new AnimeInfo
        {
            Id = 5, Title = "", Synonyms = [], Year = 2019, Format = Anime.Format.TV,
            ImageUrl = "", Tags = [], Studios = [], Relations = []
        };
        await Assert.That(restriction.Matches(prevDecade)).IsFalse();
    }

    [Test]
    public async Task Explain_ReturnsCorrectExplanations()
    {
        await Assert.That(new Format(Anime.Format.TV).Explain()).IsEqualTo("TV");
        await Assert.That(new Tag("Magic").Explain()).IsEqualTo("Magic");
        await Assert.That(new Studio("Bones").Explain()).IsEqualTo("Studio: Bones");
        await Assert.That(new ReleaseDecade(2020).Explain()).IsEqualTo("2020s");
    }

    [Test]
    public async Task ScoreRestriction_MatchesCorrectly()
    {
        var restriction = new Score(8.0);
        await Assert.That(restriction.Matches(_testAnime)).IsTrue();

        var exactRestriction = new Score(8.5);
        await Assert.That(exactRestriction.Matches(_testAnime)).IsTrue();

        var wrongRestriction = new Score(9.0);
        await Assert.That(wrongRestriction.Matches(_testAnime)).IsFalse();
    }

    [Test]
    public async Task TopRestriction_MatchesCorrectly()
    {
        var restriction = new Top(500);
        await Assert.That(restriction.Matches(_testAnime)).IsTrue();

        var exactRestriction = new Top(10);
        await Assert.That(exactRestriction.Matches(_testAnime)).IsTrue();

        var wrongRestriction = new Top(5);
        await Assert.That(wrongRestriction.Matches(_testAnime)).IsFalse();
    }

    [Test]
    public async Task BasedOnRestriction_MatchesCorrectly()
    {
        var restriction = new BasedOn(SourceMaterial.Original);
        await Assert.That(restriction.Matches(_testAnime)).IsTrue();

        var mangaRestriction = new BasedOn(SourceMaterial.Manga);
        await Assert.That(mangaRestriction.Matches(_testAnime)).IsFalse();

        var testManga = new AnimeInfo
        {
            Id = 1, Title = "Test", Synonyms = [], Year = 2024, Format = Anime.Format.TV,
            ImageUrl = "", Score = 8.5, Top = 10,
            Tags = ["Based on a Manga"], Studios = ["Bones"], Relations = []
        };
        await Assert.That(mangaRestriction.Matches(testManga)).IsTrue();
        
        var lnRestriction = new BasedOn(SourceMaterial.LightNovel);
        var testLn = new AnimeInfo
        {
            Id = 1, Title = "Test", Synonyms = [], Year = 2024, Format = Anime.Format.TV,
            ImageUrl = "", Score = 8.5, Top = 10,
            Tags = ["based on a light novel"], Studios = ["Bones"], Relations = []
        };
        await Assert.That(lnRestriction.Matches(testLn)).IsTrue();
    }

    [Test]
    public async Task NewRestrictions_Explain_ReturnsCorrectExplanations()
    {
        await Assert.That(new Score(8.5).Explain()).IsEqualTo("Score >= 8.5");
        await Assert.That(new Top(1000).Explain()).IsEqualTo("Top 1000");
        await Assert.That(new BasedOn(SourceMaterial.Original).Explain()).IsEqualTo("Original Work");
        await Assert.That(new BasedOn(SourceMaterial.Manga).Explain()).IsEqualTo("Based on a Manga");
        await Assert.That(new BasedOn(SourceMaterial.LightNovel).Explain()).IsEqualTo("Based on a Light Novel");
    }

    [Test]
    public async Task Restrictions_SerializeAndDeserializeCorrectly()
    {
        var services = new ServiceCollection();
        services.AddAnimeRestrictionSerializers();
        var provider = services.BuildServiceProvider();
        var serializer = provider.GetRequiredService<AnimeRestrictionSerializer>();

        IAnimeRestriction[] restrictions = [
            new Score(8.5),
            new Top(1000),
            new BasedOn(SourceMaterial.Manga)
        ];

        foreach (var restriction in restrictions)
        {
            var json = serializer.Serialize(restriction);
            var deserialized = serializer.Deserialize(json.AsObject());

            await Assert.That(deserialized.RestrictionDefinition.Name).IsEqualTo(restriction.RestrictionDefinition.Name);
            await Assert.That(deserialized.Explain()).IsEqualTo(restriction.Explain());
        }
    }
}