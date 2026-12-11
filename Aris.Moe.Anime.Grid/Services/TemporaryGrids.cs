using Aris.Moe.Anime.Grid.Core.Grid;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.Services;

/// <summary>
/// Grids that are stored only for a while (<see cref="TemporaryGrid"/>): admin drafts and player practice grids.
/// </summary>
public class TemporaryGridOptions
{
    public const string SectionName = "TemporaryGrids";

    /// <summary>
    /// How long an admin's draft can still be kept after it was generated.
    /// </summary>
    public TimeSpan DraftLifetime { get; set; } = TimeSpan.FromHours(1);

    /// <summary>
    /// How long a practice grid can be played. Then it is deleted with every play of it.
    /// </summary>
    public TimeSpan PracticeLifetime { get; set; } = TimeSpan.FromHours(24);

    /// <summary>
    /// Whether players can make practice grids. Existing ones stay playable until they expire.
    /// </summary>
    public bool PracticeEnabled { get; set; } = true;

    /// <summary>
    /// Practice grids one player can have at once. 0 turns the cap off.
    /// </summary>
    public int MaxPracticeGridsPerPlayer { get; set; } = 10;

    /// <summary>
    /// Practice grids all players together can have at once, so no flood of players can grow the database without
    /// end. 0 turns the cap off.
    /// </summary>
    public int MaxPracticeGrids { get; set; } = 2000;

    public TimeSpan CleanupInterval { get; set; } = TimeSpan.FromMinutes(10);
}

/// <summary>
/// Deletes expired temporary grids, with every play of them, every <see cref="TemporaryGridOptions.CleanupInterval"/>.
/// </summary>
public class TemporaryGridCleanupService(
    IServiceScopeFactory scopeFactory,
    IOptionsMonitor<TemporaryGridOptions> options,
    TimeProvider timeProvider,
    ILogger<TemporaryGridCleanupService> logger) : BackgroundService
{
    private const int BatchSize = 200;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await RunOnce(stoppingToken);

            try
            {
                var interval = options.CurrentValue.CleanupInterval;
                await Task.Delay(interval > TimeSpan.Zero ? interval : TimeSpan.FromMinutes(10), timeProvider,
                    stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    public async Task<int> RunOnce(CancellationToken ct)
    {
        var total = 0;
        try
        {
            int handled;
            do
            {
                // A scope per batch, so the change tracker doesn't grow.
                using var scope = scopeFactory.CreateScope();
                var grids = scope.ServiceProvider.GetRequiredService<IGridRepository>();
                handled = await grids.DeleteExpiredTemporary(BatchSize, ct);
                total += handled;
            } while (handled == BatchSize && !ct.IsCancellationRequested);

            if (total > 0)
                logger.LogInformation("Deleted {Count} expired drafts and practice grids.", total);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Deleting expired drafts and practice grids failed.");
        }

        return total;
    }
}
