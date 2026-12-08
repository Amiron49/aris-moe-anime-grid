using FluentResults;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.DataAccess.AniList;

/// <summary>
/// Fetches the top N most popular anime from AniList page by page, politely spaced out.
/// </summary>
public class AniListPopularityFetcher(
    AniListClient client,
    IOptionsMonitor<AniListOptions> options,
    TimeProvider timeProvider,
    ILogger<AniListPopularityFetcher> logger)
{
    public async Task<Result<AniListPopularitySnapshot>> FetchTop(CancellationToken ct = default)
    {
        var o = options.CurrentValue;
        var pageSize = Math.Clamp(o.PageSize, 1, 50);
        var pages = (int)Math.Ceiling(o.TopCount / (double)pageSize);
        var entries = new List<AniListPopularityRank>(o.TopCount);

        for (var page = 1; page <= pages; page++)
        {
            if (page > 1 && o.DelayBetweenRequests > TimeSpan.Zero)
                await Task.Delay(o.DelayBetweenRequests, timeProvider, ct);

            var pageResult = await FetchPage(page, pageSize, o, ct);
            if (pageResult.IsFailed)
                return pageResult.ToResult<AniListPopularitySnapshot>();

            foreach (var media in pageResult.Value)
            {
                if (entries.Count >= o.TopCount)
                    break;

                entries.Add(new AniListPopularityRank(entries.Count + 1, media.AniListId, media.MalId, media.Popularity));
            }

            // AniList returned a short page: there is nothing more to fetch.
            if (pageResult.Value.Count < pageSize)
                break;
        }

        logger.LogInformation("Fetched {Count} anime from the AniList popularity ranking.", entries.Count);
        return Result.Ok(new AniListPopularitySnapshot(timeProvider.GetUtcNow(), entries));
    }

    private async Task<Result<IReadOnlyList<AniListMediaPopularity>>> FetchPage(int page, int pageSize, AniListOptions o, CancellationToken ct)
    {
        var result = Result.Fail<IReadOnlyList<AniListMediaPopularity>>("Not attempted.");

        for (var attempt = 1; attempt <= Math.Max(1, o.MaxAttemptsPerPage); attempt++)
        {
            result = await client.GetMostPopular(page, pageSize, ct);
            if (result.IsSuccess)
                return result;

            if (attempt == o.MaxAttemptsPerPage)
                break;

            var wait = result.Errors.OfType<AniListRateLimitedError>().FirstOrDefault()?.RetryAfter
                       ?? o.DelayBetweenRequests;
            if (wait > o.MaxRetryAfter)
                wait = o.MaxRetryAfter;

            logger.LogWarning("AniList page {Page} failed (attempt {Attempt}): {Error}. Retrying in {Wait}.",
                page, attempt, result.Errors.FirstOrDefault()?.Message, wait);

            if (wait > TimeSpan.Zero)
                await Task.Delay(wait, timeProvider, ct);
        }

        return result;
    }
}
