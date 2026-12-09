using Aris.Moe.Anime.Grid.Core.Alerts;
using FluentResults;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.DataAccess.AniList;

/// <summary>
/// Loads the popularity list from the short-lived cache or from AniList, and decides when the next refresh is due.
/// </summary>
public class AniListPopularityUpdater(
    AniListPopularityFetcher fetcher,
    AniListPopularityCache cache,
    AniListPopularityStore store,
    IOptionsMonitor<AniListOptions> options,
    TimeProvider timeProvider,
    ILogger<AniListPopularityUpdater> logger,
    IAlerts? alerts = null)
{
    /// <summary>
    /// Loads a fresh-enough cache file into the store. Returns true if something was loaded.
    /// </summary>
    public async Task<bool> TryLoadFromCache(CancellationToken ct = default)
    {
        var snapshot = await cache.TryLoad(ct);
        if (snapshot == null)
            return false;

        store.Replace(snapshot);
        logger.LogInformation("Loaded {Count} AniList popularity entries from cache (fetched {FetchedAt}).",
            snapshot.Entries.Count, snapshot.FetchedAt);
        return true;
    }

    /// <summary>
    /// Fetches the list from AniList, replaces the store and writes the cache. On failure the store keeps the old list.
    /// </summary>
    public async Task<Result> Refresh(CancellationToken ct = default)
    {
        var result = await fetcher.FetchTop(ct);
        if (result.IsFailed)
        {
            var errors = string.Join("; ", result.Errors.Select(e => e.Message));
            logger.LogWarning("Refreshing AniList popularity failed: {Errors}", errors);
            alerts?.Raise(AlertKind.PopularityUpdateFailed,
                $"Refreshing the AniList popularity list failed; the old list stays and it retries later. {errors}");
            return result.ToResult();
        }

        store.Replace(result.Value);
        await cache.Save(result.Value, ct);
        return Result.Ok();
    }

    /// <summary>
    /// How long until the next refresh should run, based on when the loaded list was fetched.
    /// </summary>
    public TimeSpan TimeUntilNextRefresh()
    {
        if (store.FetchedAt is not { } fetchedAt)
            return TimeSpan.Zero;

        var due = fetchedAt + options.CurrentValue.RefreshInterval - timeProvider.GetUtcNow();
        return due < TimeSpan.Zero ? TimeSpan.Zero : due;
    }
}
