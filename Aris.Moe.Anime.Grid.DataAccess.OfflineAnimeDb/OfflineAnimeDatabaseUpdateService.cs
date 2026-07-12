using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Aris.Moe.Anime.Grid.DataAccess.OfflineAnimeDb;

public class OfflineAnimeDatabaseUpdateService(
    IOfflineAnimeDatabaseUpdater updater,
    ILogger<OfflineAnimeDatabaseUpdateService> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Offline Anime Database Update Service is starting.");

        using var timer = new PeriodicTimer(TimeSpan.FromHours(24));

        try
        {
            // Initial check on startup
            await updater.Update(stoppingToken);

            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await updater.Update(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            logger.LogInformation("Offline Anime Database Update Service is stopping.");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "An error occurred in the Offline Anime Database Update Service.");
        }
    }
}
