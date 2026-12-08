using Aris.Moe.Anime.Grid.Core.Anime;

namespace Aris.Moe.Anime.Grid.Core.Search;

/// <summary>
/// Estimates how obscure an anime is from local data only, for when AniList popularity isn't available:
/// <c>0.7 * rating-rank percentile + 0.3 * inverted source-count percentile</c>. 0 = very well known, 1 = obscure.
/// </summary>
public sealed class ObscurityProxy
{
    private readonly Dictionary<int, double> _byId;

    public ObscurityProxy(IReadOnlyCollection<AnimeInfo> anime, double rankWeight = 0.7)
    {
        var ranked = anime.Where(a => a.Top != null).ToList();
        var maxTop = ranked.Count == 0 ? 1 : ranked.Max(a => a.Top!.Value);

        // Percentile of the source count: share of anime listed by fewer databases.
        var sourceCounts = anime.Select(a => a.SourceCount).OrderBy(c => c).ToArray();

        _byId = new Dictionary<int, double>(anime.Count);
        foreach (var a in anime)
        {
            var topPercentile = a.Top is { } top ? (top - 1) / (double)Math.Max(1, maxTop - 1) : 1.0;
            var fewer = LowerBound(sourceCounts, a.SourceCount);
            var sourcePercentile = sourceCounts.Length <= 1 ? 1.0 : fewer / (double)(sourceCounts.Length - 1);
            _byId[a.Id] = Math.Clamp(rankWeight * topPercentile + (1 - rankWeight) * (1 - sourcePercentile), 0, 1);
        }
    }

    public double Get(AnimeInfo anime) => _byId.TryGetValue(anime.Id, out var value) ? value : 1.0;

    private static int LowerBound(int[] sorted, int value)
    {
        int lo = 0, hi = sorted.Length;
        while (lo < hi)
        {
            var mid = (lo + hi) / 2;
            if (sorted[mid] < value) lo = mid + 1;
            else hi = mid;
        }

        return lo;
    }
}
