using Aris.Moe.Anime.Grid.Core.Anime;
using Aris.Moe.Anime.Grid.Core.Popularity;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.DataAccess.AniList;

/// <summary>
/// Single popularity lookups for anime outside the top list. Results are cached in memory only (never on disk or in the
/// database) for <see cref="AniListOptions.LookupCacheDuration"/>, at most <see cref="AniListOptions.LookupCacheSize"/>
/// entries, as AniList's terms only allow short-lived caching.
/// </summary>
public sealed class AniListPopularityLookup : IAnimePopularityLookup, IDisposable
{
    private readonly AniListClient _client;
    private readonly IAnimePopularity _top;
    private readonly IOptionsMonitor<AniListOptions> _options;
    private readonly ILogger<AniListPopularityLookup> _logger;
    private readonly MemoryCache _cache;

    public AniListPopularityLookup(AniListClient client, IAnimePopularity top, IOptionsMonitor<AniListOptions> options,
        ILogger<AniListPopularityLookup> logger)
    {
        _client = client;
        _top = top;
        _options = options;
        _logger = logger;
        _cache = new MemoryCache(new MemoryCacheOptions { SizeLimit = Math.Max(1, options.CurrentValue.LookupCacheSize) });
    }

    public async Task<int?> LookupPopularity(AnimeInfo anime, CancellationToken ct = default)
    {
        if (_top.Get(anime) is { } entry)
            return entry.Popularity;

        if (!_options.CurrentValue.Enabled || !_options.CurrentValue.EnableLookups || (anime.MalId == null && anime.AniListId == null))
            return null;

        var key = (anime.MalId, anime.AniListId);
        if (_cache.TryGetValue(key, out int? cached))
            return cached;

        var result = await _client.GetPopularity(anime.MalId, anime.AniListId, _options.CurrentValue.MaxLookupWait, ct);
        if (result.IsFailed)
        {
            _logger.LogInformation("AniList popularity lookup for {Title} failed: {Error}", anime.Title,
                result.Errors.FirstOrDefault()?.Message);
            return null;
        }

        _cache.Set(key, result.Value, new MemoryCacheEntryOptions
        {
            Size = 1,
            AbsoluteExpirationRelativeToNow = _options.CurrentValue.LookupCacheDuration
        });
        return result.Value;
    }

    public void Dispose() => _cache.Dispose();
}
