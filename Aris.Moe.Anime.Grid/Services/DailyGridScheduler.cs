using Aris.Moe.Anime.Grid.Core.Daily;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.Services;

/// <summary>
/// Makes sure today and the next days always have a grid. Runs on startup and then every
/// <see cref="DailyPuzzleOptions.ScheduleInterval"/>; retries sooner after a failure (for example while the anime data is
/// still downloading). Assumes a single app instance.
/// </summary>
public class DailyGridScheduler(
    IServiceScopeFactory scopeFactory,
    IOptionsMonitor<DailyPuzzleOptions> options,
    TimeProvider timeProvider,
    ILogger<DailyGridScheduler> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var success = await RunOnce(stoppingToken);
            var wait = success ? options.CurrentValue.ScheduleInterval : options.CurrentValue.RetryInterval;

            try
            {
                await Task.Delay(wait, timeProvider, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    public async Task<bool> RunOnce(CancellationToken ct)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var service = scope.ServiceProvider.GetRequiredService<IDailyPuzzleService>();
            var result = await service.EnsureScheduled(ct);

            if (result.IsFailed)
            {
                logger.LogWarning("Scheduling daily grids failed: {Errors}", string.Join("; ", result.Errors.Select(e => e.Message)));
                return false;
            }

            if (result.Value > 0)
                logger.LogInformation("Scheduled {Count} new daily grids.", result.Value);
            return true;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return true;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Scheduling daily grids failed.");
            return false;
        }
    }
}
