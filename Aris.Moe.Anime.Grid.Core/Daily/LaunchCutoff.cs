namespace Aris.Moe.Anime.Grid.Core.Daily;

/// <summary>
/// The first puzzle date players can see. Grids before it (test days before launch) stay in the database but are hidden
/// everywhere players look: play, archive, leaderboards, stats and share links. Moving the cutoff back shows them again.
/// </summary>
public interface ILaunchCutoff
{
    /// <summary>
    /// The first visible date, or null when every date is visible.
    /// </summary>
    Task<DateOnly?> Get(CancellationToken ct = default);

    Task Set(DateOnly? firstVisibleDate, CancellationToken ct = default);
}

public static class LaunchCutoffExtensions
{
    /// <summary>
    /// Whether <paramref name="date"/> is before the cutoff. The cutoff day itself is visible.
    /// </summary>
    public static async Task<bool> IsHidden(this ILaunchCutoff cutoff, DateOnly date, CancellationToken ct = default) =>
        await cutoff.Get(ct) is { } first && date < first;

    /// <summary>
    /// <paramref name="from"/>, moved up to the cutoff if it is earlier.
    /// </summary>
    public static async Task<DateOnly> ClampFrom(this ILaunchCutoff cutoff, DateOnly from, CancellationToken ct = default) =>
        await cutoff.Get(ct) is { } first && from < first ? first : from;
}
