namespace Aris.Moe.Anime.Grid.Services;

/// <summary>
/// Closes nerf votes once their end has passed, so their result applies (and is announced) even if nobody opens the
/// votes page.
/// </summary>
public class NerfVoteCloser(IServiceScopeFactory scopes, ILogger<NerfVoteCloser> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<NerfVoteService>().CloseExpired(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Could not close expired nerf votes.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
