using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.DataAccess.AniList;

/// <summary>
/// Spaces all AniList requests of this process at least <see cref="AniListOptions.DelayBetweenRequests"/> apart and
/// stops requests entirely after a 429 until the Retry-After time has passed.
/// </summary>
public class AniListRateLimiter(IOptionsMonitor<AniListOptions> options, TimeProvider timeProvider)
{
    private readonly SemaphoreSlim _lock = new(1, 1);
    private DateTimeOffset _nextFreeSlot = DateTimeOffset.MinValue;
    private DateTimeOffset _blockedUntil = DateTimeOffset.MinValue;

    public bool IsBlocked => timeProvider.GetUtcNow() < _blockedUntil;

    public TimeSpan RetryAfter
    {
        get
        {
            var wait = Max(_blockedUntil, _nextFreeSlot) - timeProvider.GetUtcNow();
            return wait > TimeSpan.Zero ? wait : TimeSpan.Zero;
        }
    }

    public void BlockFor(TimeSpan duration)
    {
        var until = timeProvider.GetUtcNow() + duration;
        if (until > _blockedUntil)
            _blockedUntil = until;
    }

    /// <summary>
    /// Waits until the next request may be sent and reserves that slot. Returns false without waiting if the wait would
    /// be longer than <paramref name="maxWait"/>.
    /// </summary>
    public async Task<bool> WaitTurn(TimeSpan? maxWait, CancellationToken ct)
    {
        TimeSpan wait;
        await _lock.WaitAsync(ct);
        try
        {
            var now = timeProvider.GetUtcNow();
            var slot = Max(now, Max(_nextFreeSlot, _blockedUntil));
            wait = slot - now;

            if (maxWait != null && wait > maxWait.Value)
                return false;

            _nextFreeSlot = slot + options.CurrentValue.DelayBetweenRequests;
        }
        finally
        {
            _lock.Release();
        }

        if (wait > TimeSpan.Zero)
            await Task.Delay(wait, timeProvider, ct);

        return true;
    }

    private static DateTimeOffset Max(DateTimeOffset a, DateTimeOffset b) => a > b ? a : b;
}
