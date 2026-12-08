using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.Core.Daily;

/// <summary>
/// Knows which puzzle date it is. Every place that needs "today" uses this.
/// </summary>
public interface IPuzzleClock
{
    /// <summary>
    /// The current puzzle date, in the configured time zone.
    /// </summary>
    DateOnly Today { get; }

    /// <summary>
    /// When the next puzzle becomes available.
    /// </summary>
    DateTimeOffset NextRollover { get; }
}

public class PuzzleClock(TimeProvider timeProvider, IOptionsMonitor<DailyPuzzleOptions> options) : IPuzzleClock
{
    private TimeZoneInfo Zone => TimeZoneInfo.FindSystemTimeZoneById(options.CurrentValue.TimeZone);

    public DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), Zone).DateTime);

    public DateTimeOffset NextRollover
    {
        get
        {
            var zone = Zone;
            var tomorrow = Today.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
            // Midnight might not exist (DST gap); move forward until it does.
            while (zone.IsInvalidTime(tomorrow))
                tomorrow = tomorrow.AddMinutes(30);
            var offset = zone.GetUtcOffset(tomorrow);
            return new DateTimeOffset(tomorrow, offset).ToUniversalTime();
        }
    }
}
