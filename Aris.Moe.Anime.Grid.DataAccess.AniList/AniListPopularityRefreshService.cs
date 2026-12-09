using Aris.Moe.Anime.Grid.Core.Alerts;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.DataAccess.AniList;

/// <summary>
/// Keeps the AniList popularity list loaded: uses the cache on startup if it's fresh, otherwise fetches,
/// then refreshes every <see cref="AniListOptions.RefreshInterval"/> (weekly by default).
/// </summary>
public class AniListPopularityRefreshService(
    AniListPopularityUpdater updater,
    IOptionsMonitor<AniListOptions> options,
    TimeProvider timeProvider,
    ILogger<AniListPopularityRefreshService> logger,
    IAlerts? alerts = null) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.CurrentValue.Enabled)
        {
            logger.LogInformation("AniList popularity is disabled.");
            return;
        }

        try
        {
            await updater.TryLoadFromCache(stoppingToken);

            while (!stoppingToken.IsCancellationRequested)
            {
                var wait = updater.TimeUntilNextRefresh();
                if (wait > TimeSpan.Zero)
                    await Task.Delay(wait, timeProvider, stoppingToken);

                var result = await updater.Refresh(stoppingToken);
                if (result.IsFailed)
                    await Task.Delay(options.CurrentValue.RetryInterval, timeProvider, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down.
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "The AniList popularity refresh service stopped unexpectedly.");
            alerts?.Raise(AlertKind.PopularityUpdateFailed,
                $"The AniList popularity refresh stopped ({ex.GetType().Name}); no more refreshes until the app restarts.");
        }
    }
}
