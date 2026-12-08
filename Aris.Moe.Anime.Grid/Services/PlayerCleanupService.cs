using Aris.Moe.Anime.Grid.Core.Players;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.Services;

public class PlayerOptions
{
    public const string SectionName = "Players";

    /// <summary>
    /// Anonymous players not seen for this long are deleted with their data. Two years by default.
    /// </summary>
    public TimeSpan DeleteInactiveAfter { get; set; } = TimeSpan.FromDays(730);

    public TimeSpan CleanupInterval { get; set; } = TimeSpan.FromDays(1);

    public bool CleanupEnabled { get; set; } = true;
}

/// <summary>
/// Deletes inactive anonymous players once a day.
/// </summary>
public class PlayerCleanupService(
    IServiceScopeFactory scopeFactory,
    IOptionsMonitor<PlayerOptions> options,
    TimeProvider timeProvider,
    ILogger<PlayerCleanupService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            if (options.CurrentValue.CleanupEnabled)
                await RunOnce(stoppingToken);

            try
            {
                await Task.Delay(options.CurrentValue.CleanupInterval, timeProvider, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    public async Task<int> RunOnce(CancellationToken ct)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var players = scope.ServiceProvider.GetRequiredService<IPlayerRepository>();
            var cutoff = timeProvider.GetUtcNow() - options.CurrentValue.DeleteInactiveAfter;
            var deleted = await players.DeleteInactive(cutoff, ct);
            if (deleted > 0)
                logger.LogInformation("Deleted {Count} inactive players.", deleted);
            return deleted;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return 0;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Deleting inactive players failed.");
            return 0;
        }
    }
}
