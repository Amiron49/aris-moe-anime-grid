using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.DataAccess.OfflineAnimeDb;

public class OfflineAnimeDatabaseUpdateService(
    IOfflineAnimeDatabaseUpdater updater,
    IOptionsMonitor<OfflineAnimeOptions> options,
    ILogger<OfflineAnimeDatabaseUpdateService> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.CurrentValue.AutoUpdate)
        {
            logger.LogInformation("Offline Anime Database auto update is disabled.");
            return;
        }

        logger.LogInformation("Offline Anime Database Update Service is starting.");

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    var result = await updater.Update(stoppingToken);
                    if (result.IsFailed)
                        logger.LogWarning("Updating the offline anime database failed: {Errors}",
                            string.Join("; ", result.Errors.Select(e => e.Message)));
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "An error occurred in the Offline Anime Database Update Service.");
                }

                var interval = options.CurrentValue.UpdateInterval;
                await Task.Delay(interval > TimeSpan.Zero ? interval : TimeSpan.FromDays(1), stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            logger.LogInformation("Offline Anime Database Update Service is stopping.");
        }
    }
}
