using Aris.Moe.Anime.Grid.Core.Anime;
using Aris.Moe.Anime.Grid.Core.Grid.Restriction;
using Format = Aris.Moe.Anime.Grid.Core.Grid.Restriction.Format;

namespace Aris.Moe.Anime.Grid.Core.Tests;

public class RestrictionTests
{
    private readonly AnimeInfo _testAnime = new()
    {
        Id = 1,
        TitleRomanji = "Test",
        TitleEnglish = "Test",
        TitleUserPreferred = "Test",
        TitleSynonyms = [],
        Year = 2024,
        Format = Anime.Format.TV,
        Source = Source.Original,
        ImageUrl = "",
        Genres = ["Action", "Adventure"],
        Tags = ["Magic", "Cyberpunk"],
        Score = 85,
        Popularity = 10000,
        MainStudio = "Bones",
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
    public async Task ScoreRestriction_MatchesCorrectly()
    {
        var restriction = new Score(80);
        await Assert.That(restriction.Matches(_testAnime)).IsTrue();

        var exactRestriction = new Score(85);
        await Assert.That(exactRestriction.Matches(_testAnime)).IsTrue();

        var wrongRestriction = new Score(90);
        await Assert.That(wrongRestriction.Matches(_testAnime)).IsFalse();
    }

    [Test]
    public async Task PopularityRestriction_MatchesCorrectly()
    {
        var restriction = new Popularity(5000);
        await Assert.That(restriction.Matches(_testAnime)).IsTrue();

        var exactRestriction = new Popularity(10000);
        await Assert.That(exactRestriction.Matches(_testAnime)).IsTrue();

        var wrongRestriction = new Popularity(20000);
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
            Id = 2, TitleRomanji = "", TitleEnglish = "", TitleUserPreferred = "", TitleSynonyms = [], Year = 2020, Format = Anime.Format.TV,
            Source = Source.Original, ImageUrl = "", Genres = [], Tags = [], Score = 0, Popularity = 0, MainStudio = "", Relations = []
        };
        await Assert.That(restriction.Matches(anime2020)).IsTrue();

        var edgeEnd = new AnimeInfo
        {
            Id = 3, TitleRomanji = "", TitleEnglish = "", TitleUserPreferred = "", TitleSynonyms = [], Year = 2029, Format = Anime.Format.TV,
            Source = Source.Original, ImageUrl = "", Genres = [], Tags = [], Score = 0, Popularity = 0, MainStudio = "", Relations = []
        };
        await Assert.That(restriction.Matches(edgeEnd)).IsTrue();

        var nextDecade = new AnimeInfo
        {
            Id = 4, TitleRomanji = "", TitleEnglish = "", TitleUserPreferred = "", TitleSynonyms = [], Year = 2030, Format = Anime.Format.TV,
            Source = Source.Original, ImageUrl = "", Genres = [], Tags = [], Score = 0, Popularity = 0, MainStudio = "", Relations = []
        };
        await Assert.That(restriction.Matches(nextDecade)).IsFalse();

        var prevDecade = new AnimeInfo
        {
            Id = 5, TitleRomanji = "", TitleEnglish = "", TitleUserPreferred = "", TitleSynonyms = [], Year = 2019, Format = Anime.Format.TV,
            Source = Source.Original, ImageUrl = "", Genres = [], Tags = [], Score = 0, Popularity = 0, MainStudio = "", Relations = []
        };
        await Assert.That(restriction.Matches(prevDecade)).IsFalse();
    }

    [Test]
    public async Task DirectRelationTypeRestriction_MatchesCorrectly()
    {
        var restriction = new DirectRelationType(Source.Original);
        await Assert.That(restriction.Matches(_testAnime)).IsTrue();

        var wrongRestriction = new DirectRelationType(Source.Manga);
        await Assert.That(wrongRestriction.Matches(_testAnime)).IsFalse();

        var vnRestriction = new DirectRelationType(Source.VisualNovel);
        var vnAnime = new AnimeInfo
        {
            Id = 6, TitleRomanji = "", TitleEnglish = "", TitleUserPreferred = "", TitleSynonyms = [], Year = 2024, Format = Anime.Format.TV,
            Source = Source.VisualNovel, ImageUrl = "", Genres = [], Tags = [], Score = 0, Popularity = 0, MainStudio = "", Relations = []
        };
        await Assert.That(vnRestriction.Matches(vnAnime)).IsTrue();
    }

    [Test]
    public async Task Explain_ReturnsCorrectExplanations()
    {
        await Assert.That(new Format(Anime.Format.TV).Explain()).IsEqualTo("TV");
        await Assert.That(new Tag("Magic").Explain()).IsEqualTo("Magic");
        await Assert.That(new Genre("Action").Explain()).IsEqualTo("Action");
        await Assert.That(new Studio("Bones").Explain()).IsEqualTo("Studio: Bones");
        await Assert.That(new Score(85).Explain()).IsEqualTo("Score >= 85");
        await Assert.That(new Popularity(10000).Explain()).IsEqualTo("Top 10000 Anilist");
        await Assert.That(new ReleaseDecade(2020).Explain()).IsEqualTo("2020s");
        await Assert.That(new DirectRelationType(Source.Original).Explain()).IsEqualTo("Original");
    }
}