using Aris.Moe.Anime.Grid.Core.Anime;
using Aris.Moe.Anime.Grid.Core.Popularity;
using Aris.Moe.Anime.Grid.Core.Scoring;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Aris.Moe.Anime.Grid.Core.Tests;

public class RarityTests
{
    private static AnimeInfo Anime(int id, int? top = null, int sources = 5) => new()
    {
        Id = id, MalId = id, Title = $"Anime {id}", Synonyms = [], Year = 2020, Format = Format.TV, ImageUrl = "",
        Tags = [], Studios = [], Relations = [], Top = top, SourceCount = sources
    };

    private sealed class Setup
    {
        public IAnimePopularity Popularity { get; } = Substitute.For<IAnimePopularity>();
        public IAnimePopularityLookup Lookup { get; } = Substitute.For<IAnimePopularityLookup>();
        public IAnimeRepository Repository { get; } = Substitute.For<IAnimeRepository>();
        public ScoringOptions Options { get; } = new();

        public IAnimeRarity Create()
        {
            var monitor = Substitute.For<IOptionsMonitor<ScoringOptions>>();
            monitor.CurrentValue.Returns(Options);
            return new AnimeRarity(Popularity, Lookup, new ObscurityProxyProvider(Repository, monitor), monitor);
        }

        public void TopList(int count, int lowestPopularity, params (AnimeInfo Anime, int Rank)[] entries)
        {
            Popularity.IsLoaded.Returns(true);
            Popularity.Count.Returns(count);
            Popularity.LowestPopularity.Returns(lowestPopularity);
            foreach (var (anime, rank) in entries)
                Popularity.Get(anime).Returns(new PopularityEntry(rank, 100_000 - rank));
        }
    }

    [Test]
    public async Task InTopList_MostPopularIsZero_LastIsHalf()
    {
        var setup = new Setup();
        var first = Anime(1);
        var last = Anime(2);
        var middle = Anime(3);
        setup.TopList(500, 50_000, (first, 1), (last, 500), (middle, 250));
        var rarity = setup.Create();

        await Assert.That(await rarity.Obscurity(first)).IsEqualTo(0);
        await Assert.That(await rarity.Obscurity(last)).IsEqualTo(0.5);
        // 0.5 * 249 / 499 = 0.2495 -> 25 + 50 * 0.2495 = 37.475
        await Assert.That(await rarity.CellScore(middle)).IsEqualTo(37);
        await setup.Lookup.DidNotReceive().LookupPopularity(Arg.Any<AnimeInfo>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task OutsideTopList_UsesLookupOnLogScale()
    {
        var setup = new Setup();
        setup.TopList(500, 50_000);
        var obscure = Anime(10);
        var almostTop = Anime(11);
        var unknown = Anime(12);
        setup.Lookup.LookupPopularity(obscure, Arg.Any<CancellationToken>()).Returns(9);
        setup.Lookup.LookupPopularity(almostTop, Arg.Any<CancellationToken>()).Returns(49_999);
        setup.Lookup.LookupPopularity(unknown, Arg.Any<CancellationToken>()).Returns(0);
        var rarity = setup.Create();

        // ln(10) / ln(50001) = 0.2128 -> 0.5 + 0.5 * 0.7872 = 0.894 -> 25 + 50 * 0.894 = 69.7
        await Assert.That(await rarity.CellScore(obscure)).IsEqualTo(70);
        await Assert.That(await rarity.CellScore(almostTop)).IsEqualTo(50);
        await Assert.That(await rarity.CellScore(unknown)).IsEqualTo(75);
    }

    [Test]
    public async Task AniListUnavailable_FallsBackToProxy()
    {
        var setup = new Setup();
        setup.TopList(500, 50_000);
        var wellKnown = Anime(1, top: 1, sources: 10);
        var obscure = Anime(2, top: 100, sources: 1);
        var unranked = Anime(3, top: null, sources: 1);
        setup.Repository.GetAll().Returns([wellKnown, obscure, unranked]);
        setup.Lookup.LookupPopularity(Arg.Any<AnimeInfo>(), Arg.Any<CancellationToken>()).Returns((int?)null);
        var rarity = setup.Create();

        await Assert.That(await rarity.Obscurity(wellKnown)).IsEqualTo(0);
        await Assert.That(await rarity.Obscurity(obscure)).IsEqualTo(1);
        await Assert.That(await rarity.Obscurity(unranked)).IsEqualTo(1);
    }

    [Test]
    public async Task NoTopList_NeverLooksUp()
    {
        var setup = new Setup();
        setup.Popularity.IsLoaded.Returns(false);
        setup.Repository.GetAll().Returns([Anime(1, top: 1)]);
        var rarity = setup.Create();

        await rarity.Obscurity(Anime(1, top: 1));

        await setup.Lookup.DidNotReceive().LookupPopularity(Arg.Any<AnimeInfo>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task EstimateObscurity_NeverLooksUp()
    {
        var setup = new Setup();
        setup.TopList(500, 50_000);
        setup.Repository.GetAll().Returns([Anime(1, top: 1)]);
        var rarity = setup.Create();

        await rarity.EstimateObscurity(Anime(1, top: 1));

        await setup.Lookup.DidNotReceive().LookupPopularity(Arg.Any<AnimeInfo>(), Arg.Any<CancellationToken>());
    }

    [Test]
    // Cell points 25 to 75 map back to rarity 0 to 100; the cut-offs 40, 70 and 90 are on the rarity scale.
    [Arguments(0, RarityTier.Common)]
    [Arguments(25, RarityTier.Common)]
    [Arguments(44, RarityTier.Common)]
    [Arguments(45, RarityTier.Uncommon)]
    [Arguments(59, RarityTier.Uncommon)]
    [Arguments(60, RarityTier.Rare)]
    [Arguments(69, RarityTier.Rare)]
    [Arguments(70, RarityTier.VeryRare)]
    [Arguments(75, RarityTier.VeryRare)]
    public async Task Tiers_FollowConfiguredCutoffs(int score, RarityTier expected)
    {
        await Assert.That(new Setup().Create().Tier(score)).IsEqualTo(expected);
    }

    [Test]
    public async Task Placeholder_ScoresZero()
    {
        var rarity = new Setup().Create();
        await Assert.That(await rarity.Obscurity(AnimeInfo.UnresolveAbleAnime)).IsEqualTo(0);
        await Assert.That(await rarity.CellScore(AnimeInfo.UnresolveAbleAnime)).IsEqualTo(0);
    }

    [Test]
    [Arguments(0.0, 25)]
    [Arguments(0.02, 26)]
    [Arguments(0.5, 50)]
    [Arguments(1.0, 75)]
    public async Task CellScore_SqueezedBetweenMinAndMax(double obscurity, int expected)
    {
        await Assert.That(new Setup().Create().ToCellScore(obscurity)).IsEqualTo(expected);
    }

    [Test]
    public async Task CellScore_FollowsConfiguredRange()
    {
        var setup = new Setup();
        setup.Options.MinCellScore = 0;
        setup.Options.MaxCellScore = 100;
        var rarity = setup.Create();

        await Assert.That(rarity.ToCellScore(0.61)).IsEqualTo(61);
        await Assert.That(rarity.MaxCellScore).IsEqualTo(100);
        await Assert.That(rarity.Tier(70)).IsEqualTo(RarityTier.Rare);
    }
}
