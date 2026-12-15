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
        await Assert.That(new Format(Anime.Format.TV).Explain()).IsEqualTo("TV series");
        await Assert.That(new Format(Anime.Format.Movie).Describe()).IsEqualTo("Released as a movie.");
        await Assert.That(new Tag("isekai").Explain()).IsEqualTo("Tag: Isekai");
        await Assert.That(new Tag("boys love").Explain()).IsEqualTo("Tag: Boys Love");
        await Assert.That(new Tag("Isekai").Describe()).StartsWith("Someone from our world");
        await Assert.That(new Studio("bones").Explain()).IsEqualTo("Studio: Bones");
        await Assert.That(new Studio("mappa").Explain()).IsEqualTo("Studio: MAPPA");
        await Assert.That(new Studio("mappa").Describe()).IsEqualTo("Animated by MAPPA.");
        await Assert.That(new Studio("tms entertainment co., ltd.").Explain()).IsEqualTo("Studio: TMS Entertainment");
        await Assert.That(new Studio("Studio Ghibli").Explain()).IsEqualTo("Studio: Studio Ghibli");
        await Assert.That(new ReleaseDecade(2010).Explain()).IsEqualTo("Released in the 2010s");
        await Assert.That(new ReleaseDecade(2010).Describe()).IsEqualTo("First aired between 2010 and 2019.");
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
        await Assert.That(new Score(8.0).Explain()).IsEqualTo("Rated 8.0+");
        await Assert.That(new Score(8.0).Describe()).IsEqualTo("Average rating of 8.0 or higher across anime databases.");
        await Assert.That(new Top(100).Explain()).IsEqualTo("Top 100 rated");
        await Assert.That(new Top(100).Describe()).IsEqualTo("Among the 100 highest-rated anime.");
        await Assert.That(new Popular(100).Explain()).IsEqualTo("Top 100 most popular");
        await Assert.That(new Popular(100).Describe()).IsEqualTo("Among the 100 most popular anime on AniList, based on this week's ranking.");
        await Assert.That(new BasedOn(SourceMaterial.Original).Explain()).IsEqualTo("Original work");
        await Assert.That(new BasedOn(SourceMaterial.Manga).Explain()).IsEqualTo("Based on a manga");
        await Assert.That(new BasedOn(SourceMaterial.LightNovel).Explain()).IsEqualTo("Based on a light novel");
        await Assert.That(new BasedOn(SourceMaterial.Manga).Describe()).IsEqualTo("Adapted from a manga.");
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
            new BasedOn(SourceMaterial.Manga),
            new Popular(250),
            new Tag("isekai"),
            new Studio("mappa"),
            new ReleaseDecade(1990),
            new ReleasedBefore(2000),
            new Format(Anime.Format.Movie),
            new Season(AiringSeason.Fall),
            new EpisodeCount(EpisodeRange.TwoCour),
            new EpisodeCount(EpisodeRange.FiftyPlus),
            new Producer("aniplex"),
            new TitleTrait(TitleTraits.Honorific),
            new TitleStartsWith("K"),
            new Unpopular(500)
        ];

        foreach (var restriction in restrictions)
        {
            var json = serializer.Serialize(restriction);
            var deserialized = serializer.Deserialize(json.AsObject());

            await Assert.That(deserialized.RestrictionDefinition.Name).IsEqualTo(restriction.RestrictionDefinition.Name);
            await Assert.That(deserialized.Explain()).IsEqualTo(restriction.Explain());
            await Assert.That(deserialized.Identity).IsEqualTo(restriction.Identity);
        }
    }

    [Test]
    public async Task EnumRestrictions_SerializeByName_AndReadLegacyNumbers()
    {
        var services = new ServiceCollection();
        services.AddAnimeRestrictionSerializers();
        var serializer = services.BuildServiceProvider().GetRequiredService<AnimeRestrictionSerializer>();

        var json = serializer.Serialize(new Format(Anime.Format.Movie));
        await Assert.That(json["value"]!.GetValue<string>()).IsEqualTo("Movie");

        var legacy = serializer.Deserialize(JsonNode.Parse("""{"type":"BasedOn","value":1}""")!.AsObject());
        await Assert.That(((BasedOn)legacy).Config).IsEqualTo(SourceMaterial.Manga);
    }

    [Test]
    public async Task PopularRestriction_MatchesByPopularityRank()
    {
        var anime = new AnimeInfo
        {
            Id = 9, Title = "", Synonyms = [], Year = 2020, Format = Anime.Format.TV,
            ImageUrl = "", Tags = [], Studios = [], Relations = [], PopularityRank = 120
        };

        await Assert.That(new Popular(250).Matches(anime)).IsTrue();
        await Assert.That(new Popular(100).Matches(anime)).IsFalse();

        anime.PopularityRank = null;
        await Assert.That(new Popular(500).Matches(anime)).IsFalse();
    }

    [Test]
    public async Task Identity_IsCaseInsensitiveAndTypeSpecific()
    {
        await Assert.That(((IAnimeRestriction)new Tag("Isekai")).Identity).IsEqualTo(((IAnimeRestriction)new Tag("isekai")).Identity);
        await Assert.That(((IAnimeRestriction)new Tag("mappa")).Identity).IsNotEqualTo(((IAnimeRestriction)new Studio("mappa")).Identity);
    }

    [Test]
    public async Task Families_AndDateFlag_AreSet()
    {
        await Assert.That(new Score(8).RestrictionDefinitionOf().Family).IsEqualTo(RestrictionFamily.Rating);
        await Assert.That(new Top(8).RestrictionDefinitionOf().Family).IsEqualTo(RestrictionFamily.Rating);
        await Assert.That(new Popular(8).RestrictionDefinitionOf().Family).IsEqualTo(RestrictionFamily.Popularity);
        await Assert.That(new BasedOn(SourceMaterial.Manga).RestrictionDefinitionOf().Family).IsEqualTo(RestrictionFamily.Source);
        await Assert.That(new ReleaseDecade(1990).RestrictionDefinitionOf().IsDateRelated).IsTrue();
        await Assert.That(new ReleasedBefore(2000).RestrictionDefinitionOf().IsDateRelated).IsTrue();
        await Assert.That(new ReleasedBefore(2000).RestrictionDefinitionOf().Family).IsEqualTo(RestrictionFamily.Time);
        await Assert.That(new Tag("x").RestrictionDefinitionOf().IsDateRelated).IsFalse();
    }

    [Test]
    public async Task ReleasedBefore_MatchesEarlierYearsOnly()
    {
        var restriction = new ReleasedBefore(2000);
        AnimeInfo Aired(int year) => new()
        {
            Id = 1, Title = "", Synonyms = [], Year = year, Format = Anime.Format.TV, ImageUrl = "", Tags = [],
            Studios = [], Relations = [], Producers = []
        };

        await Assert.That(restriction.Matches(Aired(1963))).IsTrue();
        await Assert.That(restriction.Matches(Aired(1999))).IsTrue();
        await Assert.That(restriction.Matches(Aired(2000))).IsFalse();
        await Assert.That(restriction.Matches(Aired(0))).IsFalse();
        await Assert.That(restriction.Explain()).IsEqualTo("Released before 2000");
        await Assert.That(restriction.Describe()).IsEqualTo("First aired in 1999 or earlier.");
        await Assert.That(((IAnimeRestriction)restriction).Identity).IsEqualTo("ReleasedBefore:2000");
    }

    private static AnimeInfo Make(AiringSeason season = AiringSeason.Unknown, int episodes = 0, params string[] producers) => new()
    {
        Id = 5, Title = "", Synonyms = [], Year = 2020, Format = Anime.Format.TV, ImageUrl = "", Tags = [],
        Studios = ["bones"], Relations = [], Season = season, Episodes = episodes, Producers = producers
    };

    [Test]
    public async Task SeasonRestriction_MatchesTheSeasonInAnyYear()
    {
        await Assert.That(new Season(AiringSeason.Fall).Matches(Make(AiringSeason.Fall))).IsTrue();
        await Assert.That(new Season(AiringSeason.Fall).Matches(Make(AiringSeason.Spring))).IsFalse();
        await Assert.That(new Season(AiringSeason.Fall).Matches(Make())).IsFalse();
        await Assert.That(new Season(AiringSeason.Fall).Explain()).IsEqualTo("Fall season");
        await Assert.That(new Season(AiringSeason.Winter).Describe()).Contains("January to March");
    }

    [Test]
    [Arguments(0, new EpisodeRange[0])]
    [Arguments(1, new EpisodeRange[0])]
    [Arguments(8, new EpisodeRange[0])]
    [Arguments(9, new[] { EpisodeRange.OneCour })]
    [Arguments(14, new[] { EpisodeRange.OneCour })]
    [Arguments(15, new[] { EpisodeRange.TwoCour })]
    [Arguments(28, new[] { EpisodeRange.TwoCour })]
    [Arguments(29, new[] { EpisodeRange.Long })]
    [Arguments(50, new[] { EpisodeRange.Long, EpisodeRange.FiftyPlus })]
    [Arguments(99, new[] { EpisodeRange.Long, EpisodeRange.FiftyPlus })]
    [Arguments(100, new[] { EpisodeRange.VeryLong, EpisodeRange.FiftyPlus })]
    [Arguments(1100, new[] { EpisodeRange.VeryLong, EpisodeRange.FiftyPlus })]
    public async Task EpisodeCount_Ranges_ForFinishedAnime(int episodes, EpisodeRange[] expected)
    {
        var anime = Make(episodes: episodes);
        anime.Status = AiringStatus.Finished;
        foreach (var range in Enum.GetValues<EpisodeRange>())
            await Assert.That(new EpisodeCount(range).Matches(anime)).IsEqualTo(expected.Contains(range));
    }

    [Test]
    public async Task EpisodeCount_AiringShows_OnlyCountForOpenRanges()
    {
        var airing = Make(episodes: 12);
        airing.Status = AiringStatus.Ongoing;
        await Assert.That(new EpisodeCount(EpisodeRange.OneCour).Matches(airing)).IsFalse();

        var onePiece = Make(episodes: 1168);
        onePiece.Status = AiringStatus.Ongoing;
        await Assert.That(new EpisodeCount(EpisodeRange.FiftyPlus).Matches(onePiece)).IsTrue();
        await Assert.That(new EpisodeCount(EpisodeRange.VeryLong).Matches(onePiece)).IsTrue();

        await Assert.That(EpisodeCount.Generated).DoesNotContain(EpisodeRange.Long);
        await Assert.That(new EpisodeCount(EpisodeRange.FiftyPlus).Explain()).IsEqualTo("Long-runner (50+ episodes)");
        await Assert.That(new EpisodeCount(EpisodeRange.OneCour).Describe()).Contains("each season is listed separately");
    }

    [Test]
    [Arguments("Naruto", TitleTraits.OneWord)]
    [Arguments("Toradora!", TitleTraits.OneWord)]
    [Arguments("Steins;Gate", TitleTraits.OneWord)]
    [Arguments("Mob Psycho 100", TitleTraits.HasNumber)]
    [Arguments("Hunter x Hunter (2011)", TitleTraits.HasNumber)]
    [Arguments("Sword Art Online II", TitleTraits.HasNumber)]
    [Arguments("Overlord IV", TitleTraits.HasNumber)]
    [Arguments("Hunter X Hunter", TitleTraits.None)]
    [Arguments("Shingeki no Kyojin", TitleTraits.None)]
    [Arguments("Komi-san wa, Comyushou desu.", TitleTraits.Honorific)]
    [Arguments("Kaguya-sama wa Kokurasetai", TitleTraits.Honorific)]
    [Arguments("Jibaku Shounen Hanako-kun", TitleTraits.Honorific)]
    [Arguments("Sansha Sanyou", TitleTraits.None)]
    [Arguments("Uchi no Kaisha no Chiisai Senpai no Hanashi", TitleTraits.Honorific)]
    [Arguments("Seishun Buta Yarou wa Bunny Girl Senpai no Yume wo Minai", TitleTraits.Honorific)]
    [Arguments("Mahou Sensei Negima!", TitleTraits.Honorific)]
    [Arguments("Enen no Shouboutai: San no Shou", TitleTraits.None)]
    [Arguments("Wu Dong Qian Kun", TitleTraits.None)]
    [Arguments("Jackie Chan Adventures", TitleTraits.None)]
    [Arguments("Senseis", TitleTraits.OneWord)]
    [Arguments("K-On!", TitleTraits.OneWord)]
    [Arguments("Mob Psycho 100 II", TitleTraits.HasNumber)]
    public async Task TitleTraits_AreReadFromTheMainTitle(string title, TitleTraits expected)
    {
        await Assert.That(TitleTraitsOf.Compute(title)).IsEqualTo(expected);
    }

    [Test]
    public async Task TitleTrait_IgnoresSynonyms_AndFollowsTitleChanges()
    {
        var anime = Make();
        anime.Title = "Shingeki no Kyojin";
        anime.Synonyms = ["Attack on Titan", "Shingeki"];
        await Assert.That(new TitleTrait(TitleTraits.OneWord).Matches(anime)).IsFalse();

        anime.Title = "Bleach";
        await Assert.That(new TitleTrait(TitleTraits.OneWord).Matches(anime)).IsTrue();
        await Assert.That(new TitleTrait(TitleTraits.None).Matches(anime)).IsFalse();
    }

    [Test]
    [Arguments("Kimetsu no Yaiba", "K", true)]
    [Arguments("kimetsu no Yaiba", "K", true)]
    [Arguments("Ōkami Kodomo", "O", true)]
    [Arguments("The Promised Neverland", "T", true)]
    [Arguments("[Oshi no Ko]", "O", false)]
    [Arguments("86", "E", false)]
    [Arguments("Kimetsu no Yaiba", "S", false)]
    public async Task TitleStartsWith_UsesTheFirstLetter(string title, string letter, bool expected)
    {
        var anime = Make();
        anime.Title = title;
        await Assert.That(new TitleStartsWith(letter).Matches(anime)).IsEqualTo(expected);
    }

    [Test]
    public async Task Unpopular_NeedsALoadedList()
    {
        var anime = Make();
        anime.PopularityRank = null;
        anime.PopularityKnown = false;
        await Assert.That(new Unpopular(500).Matches(anime)).IsFalse();

        anime.PopularityKnown = true;
        await Assert.That(new Unpopular(500).Matches(anime)).IsTrue();

        anime.PopularityRank = 499;
        await Assert.That(new Unpopular(500).Matches(anime)).IsFalse();
        anime.PopularityRank = 501;
        await Assert.That(new Unpopular(500).Matches(anime)).IsTrue();
        await Assert.That(new Unpopular(500).Explain()).IsEqualTo("Outside the top 500 most popular");
    }

    [Test]
    public async Task Conflicts_RatingAndPopularity_ExceptUnpopular()
    {
        bool Conflicts(IAnimeRestriction a, IAnimeRestriction b) => RestrictionFamilyExtensions.Conflicts(a, b);

        await Assert.That(Conflicts(new Top(10), new Popular(250))).IsTrue();
        await Assert.That(Conflicts(new Score(8.5), new Popular(100))).IsTrue();
        await Assert.That(Conflicts(new Top(10), new Score(8))).IsTrue();
        await Assert.That(Conflicts(new Popular(100), new Unpopular(500))).IsTrue();
        await Assert.That(Conflicts(new Top(100), new Unpopular(500))).IsFalse();
        await Assert.That(Conflicts(new Unpopular(500), new Score(8))).IsFalse();
        await Assert.That(Conflicts(new TitleTrait(TitleTraits.OneWord), new TitleStartsWith("K"))).IsTrue();
        await Assert.That(Conflicts(new Tag("isekai"), new Tag("magic"))).IsFalse();
        await Assert.That(Conflicts(new Tag("isekai"), new Popular(100))).IsFalse();
    }

    [Test]
    public async Task ProducerRestriction_MatchesProducersNotStudios()
    {
        await Assert.That(new Producer("Aniplex").Matches(Make(producers: ["aniplex", "dentsu"]))).IsTrue();
        await Assert.That(new Producer("bones").Matches(Make(producers: ["aniplex"]))).IsFalse();
        await Assert.That(new Producer("aniplex").Explain()).IsEqualTo("Producer: Aniplex");
        await Assert.That(new Producer("tv tokyo").Explain()).IsEqualTo("Producer: TV Tokyo");
        await Assert.That(new Producer("at-x").Explain()).IsEqualTo("Producer: AT-X");
    }

    [Test]
    public async Task MetaTags_AreExcludedByDefault()
    {
        var options = new GridGenerationOptions();
        await Assert.That(options.ExcludedTags).Contains("japanese production");
        await Assert.That(options.ExcludedTags).Contains("based on a manga");
        await Assert.That(options.ExcludedTags).Contains("hentai");
        await Assert.That(options.ExcludedTags).DoesNotContain("isekai");
    }

    [Test]
    public async Task NewFamilies_AreLimitedWhereTheyWouldRepeat()
    {
        await Assert.That(new Season(AiringSeason.Fall).RestrictionDefinitionOf().Family.IsLimitedToOnePerGrid()).IsTrue();
        await Assert.That(new EpisodeCount(EpisodeRange.Long).RestrictionDefinitionOf().Family.IsLimitedToOnePerGrid()).IsTrue();
        await Assert.That(new Producer("x").RestrictionDefinitionOf().Family.IsLimitedToOnePerGrid()).IsFalse();
    }
}

internal static class RestrictionTestExtensions
{
    public static IAnimeRestrictionDefinition RestrictionDefinitionOf(this IAnimeRestriction restriction) => restriction.RestrictionDefinition;
}
