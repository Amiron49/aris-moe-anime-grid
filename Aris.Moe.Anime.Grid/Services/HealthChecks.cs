using Aris.Moe.Anime.Grid.Core;
using Aris.Moe.Anime.Grid.Core.Popularity;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Aris.Moe.Anime.Grid.Services;

/// <summary>
/// Unhealthy until the anime data is loaded: without it there is nothing to play.
/// </summary>
public class AnimeDataHealthCheck(IAnimeRepository repository) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default) =>
        Task.FromResult(repository.IsLoaded
            ? HealthCheckResult.Healthy("Anime data loaded.")
            : HealthCheckResult.Unhealthy("Anime data is not loaded yet."));
}

/// <summary>
/// Degraded (not unhealthy) without the AniList top 500: the game works, only popularity rules and exact scores are
/// missing.
/// </summary>
public class PopularityHealthCheck(IAnimePopularity popularity) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default) =>
        Task.FromResult(popularity.IsLoaded
            ? HealthCheckResult.Healthy($"{popularity.Count} popular anime loaded, fetched {popularity.FetchedAt:u}.")
            : HealthCheckResult.Degraded("The AniList popularity list is not loaded."));
}

public static class HealthResponse
{
    /// <summary>
    /// Writes the overall status and each check's status and description as JSON.
    /// </summary>
    public static Task Write(HttpContext context, HealthReport report)
    {
        context.Response.ContentType = "application/json";
        return context.Response.WriteAsJsonAsync(new
        {
            status = report.Status.ToString(),
            checks = report.Entries.ToDictionary(e => e.Key, e => new
            {
                status = e.Value.Status.ToString(),
                description = e.Value.Description
            })
        });
    }
}
