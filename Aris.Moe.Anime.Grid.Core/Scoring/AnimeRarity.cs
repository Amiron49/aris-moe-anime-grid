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
    /// Like <see cref="Obscurity"/> but never makes a request: uses the top list or the local estimate.
    /// </summary>
    Task<double> EstimateObscurity(AnimeInfo anime);

    /// <summary>
    /// round(100 * obscurity).
    /// </summary>
    async Task<int> CellScore(AnimeInfo anime, CancellationToken ct = default) =>
        (int)Math.Round(100 * await Obscurity(anime, ct), MidpointRounding.AwayFromZero);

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
    public async Task<double> Obscurity(AnimeInfo anime, CancellationToken ct = default)
    {
        if (anime.Id == AnimeInfo.UnresolveAbleAnime.Id)
            return 0;

        if (FromTopList(anime) is { } fromTop)
            return fromTop;

        if (popularity.IsLoaded && popularity.LowestPopularity is { } lowest)
        {
            var count = await lookup.LookupPopularity(anime, ct);
            if (count != null)
                return FromPopularityCount(count.Value, lowest);
        }

        return await FromProxy(anime);
    }

    public async Task<double> EstimateObscurity(AnimeInfo anime)
    {
        if (anime.Id == AnimeInfo.UnresolveAbleAnime.Id)
            return 0;

        return FromTopList(anime) ?? await FromProxy(anime);
    }

    public RarityTier Tier(int cellScore)
    {
        var o = options.CurrentValue;
        if (cellScore >= o.VeryRareFrom) return RarityTier.VeryRare;
        if (cellScore >= o.RareFrom) return RarityTier.Rare;
        if (cellScore >= o.UncommonFrom) return RarityTier.Uncommon;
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
