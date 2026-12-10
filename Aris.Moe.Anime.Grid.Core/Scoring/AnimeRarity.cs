using Aris.Moe.Anime.Grid.Core.Anime;
using Aris.Moe.Anime.Grid.Core.Popularity;
using Aris.Moe.Anime.Grid.Core.Search;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.Core.Scoring;

public interface IAnimeRarity
{
    /// <summary>
    /// How obscure an anime is, from 0 (everyone knows it) to 1 (almost nobody does). May make one AniList lookup for
    /// anime outside the popularity top list; falls back to a local estimate when AniList isn't available.
    /// </summary>
    Task<double> Obscurity(AnimeInfo anime, CancellationToken ct = default);

    /// <summary>
    /// Like <see cref="Obscurity"/>, and also says where the number came from.
    /// </summary>
    Task<RarityMeasure> Measure(AnimeInfo anime, CancellationToken ct = default);

    /// <summary>
    /// Like <see cref="Obscurity"/> but never makes a request: uses the top list or the local estimate.
    /// </summary>
    Task<double> EstimateObscurity(AnimeInfo anime);

    /// <summary>
    /// Points for a cell answered with this anime: <see cref="ToCellScore"/> of its obscurity. The placeholder for a
    /// missing anime scores 0.
    /// </summary>
    async Task<int> CellScore(AnimeInfo anime, CancellationToken ct = default) =>
        anime.Id == AnimeInfo.UnresolveAbleAnime.Id ? 0 : ToCellScore(await Obscurity(anime, ct));

    /// <summary>
    /// round(min + (max - min) * obscurity), with min and max from <see cref="ScoringOptions"/>.
    /// </summary>
    int ToCellScore(double obscurity);

    /// <summary>
    /// The most points a single cell can score.
    /// </summary>
    int MaxCellScore { get; }

    /// <summary>
    /// The tier of a stored cell score: the score is turned back into rarity (0 to 100) and compared with the cut-offs.
    /// </summary>
    RarityTier Tier(int cellScore);
}

/// <summary>
/// Caches the <see cref="ObscurityProxy"/> for the current anime data.
/// </summary>
public class ObscurityProxyProvider(IAnimeRepository repository, IOptionsMonitor<ScoringOptions> options)
{
    private (AnimeInfo[] Source, ObscurityProxy Proxy)? _current;

    public async Task<ObscurityProxy> Get()
    {
        var anime = await repository.GetAll();
        var current = _current;
        if (current != null && ReferenceEquals(current.Value.Source, anime))
            return current.Value.Proxy;

        var proxy = new ObscurityProxy(anime, options.CurrentValue.ProxyRankWeight);
        _current = (anime, proxy);
        return proxy;
    }
}

public class AnimeRarity(
    IAnimePopularity popularity,
    IAnimePopularityLookup lookup,
    ObscurityProxyProvider proxyProvider,
    IOptionsMonitor<ScoringOptions> options) : IAnimeRarity
{
    public async Task<double> Obscurity(AnimeInfo anime, CancellationToken ct = default) =>
        (await Measure(anime, ct)).Obscurity;

    public async Task<RarityMeasure> Measure(AnimeInfo anime, CancellationToken ct = default)
    {
        if (anime.Id == AnimeInfo.UnresolveAbleAnime.Id)
            return new RarityMeasure(0, RaritySource.Placeholder);

        if (FromTopList(anime) is { } fromTop)
            return new RarityMeasure(fromTop, RaritySource.TopList);

        if (popularity.IsLoaded && popularity.LowestPopularity is { } lowest)
        {
            var count = await lookup.LookupPopularity(anime, ct);
            if (count != null)
                return new RarityMeasure(FromPopularityCount(count.Value, lowest), RaritySource.Lookup);
        }

        return new RarityMeasure(await FromProxy(anime), RaritySource.LocalEstimate);
    }

    public async Task<double> EstimateObscurity(AnimeInfo anime)
    {
        if (anime.Id == AnimeInfo.UnresolveAbleAnime.Id)
            return 0;

        return FromTopList(anime) ?? await FromProxy(anime);
    }

    public int ToCellScore(double obscurity)
    {
        var o = options.CurrentValue;
        return (int)Math.Round(o.MinCellScore + (o.MaxCellScore - o.MinCellScore) * Math.Clamp(obscurity, 0, 1),
            MidpointRounding.AwayFromZero);
    }

    public int MaxCellScore => options.CurrentValue.MaxCellScore;

    public RarityTier Tier(int cellScore)
    {
        var o = options.CurrentValue;
        var span = Math.Max(1, o.MaxCellScore - o.MinCellScore);
        var rarity = 100.0 * (cellScore - o.MinCellScore) / span;
        if (rarity >= o.VeryRareFrom) return RarityTier.VeryRare;
        if (rarity >= o.RareFrom) return RarityTier.Rare;
        if (rarity >= o.UncommonFrom) return RarityTier.Uncommon;
        return RarityTier.Common;
    }

    /// <summary>
    /// Rank 1 is 0, the last rank of the list is <see cref="ScoringOptions.TopListShare"/>.
    /// </summary>
    private double? FromTopList(AnimeInfo anime)
    {
        if (popularity.Get(anime) is not { } entry)
            return null;

        var share = options.CurrentValue.TopListShare;
        var last = Math.Max(2, popularity.Count);
        return share * (entry.Rank - 1) / (last - 1);
    }

    /// <summary>
    /// share + (1 - share) * (1 - ln(1 + p) / ln(1 + p500)), clamped to share..1.
    /// </summary>
    private double FromPopularityCount(int count, int lowestInTopList)
    {
        var share = options.CurrentValue.TopListShare;
        var ratio = Math.Log(1 + Math.Max(0, count)) / Math.Log(1 + Math.Max(1, lowestInTopList));
        return Math.Clamp(share + (1 - share) * (1 - ratio), share, 1);
    }

    private async Task<double> FromProxy(AnimeInfo anime)
    {
        var proxy = await proxyProvider.Get();
        return proxy.Get(anime);
    }
}

/// <summary>
/// Where an obscurity value came from.
/// </summary>
public enum RaritySource
{
    /// <summary>The placeholder for a missing anime.</summary>
    Placeholder,
    /// <summary>The weekly AniList popularity top list.</summary>
    TopList,
    /// <summary>A single AniList lookup (possibly cached).</summary>
    Lookup,
    /// <summary>The local estimate, used when AniList isn't available.</summary>
    LocalEstimate
}

public readonly record struct RarityMeasure(double Obscurity, RaritySource Source);
