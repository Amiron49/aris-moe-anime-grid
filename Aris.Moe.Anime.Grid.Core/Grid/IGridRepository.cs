namespace Aris.Moe.Anime.Grid.Core.Grid;

/// <summary>
/// A grid scheduled for a date.
/// </summary>
public record ScheduledGrid(DateOnly Date, GridDefinition Grid);

/// <summary>
/// A grid an admin made outside the daily schedule. Players reach it only through its link; plays of it never count
/// toward stats, streaks or leaderboards.
/// </summary>
/// <param name="Name">Shown to players above the grid; optional.</param>
public record CustomGrid(GridDefinition Grid, string? Name, DateTimeOffset CreatedAt);

public class GridAlreadyPlayedException(DateOnly date)
    : InvalidOperationException($"The grid for {date:yyyy-MM-dd} has already been played and can't be replaced.");

public interface IGridRepository
{
    Task Save(GridDefinition grid);
    Task<GridDefinition?> Get(Guid id);
    Task<GridDefinition?> GetByDate(DateOnly date);

    /// <summary>
    /// Links a saved grid to a date. Returns false if the date already has a grid (or the grid is already used on
    /// another date).
    /// </summary>
    Task<bool> AssignToDate(Guid gridId, DateOnly date);

    /// <summary>
    /// Whether any player has opened this grid.
    /// </summary>
    Task<bool> HasBeenPlayed(Guid gridDefinitionId);

    /// <summary>
    /// How many players have opened this grid.
    /// </summary>
    Task<int> CountPlays(Guid gridDefinitionId);

    /// <summary>
    /// Saves <paramref name="grid"/> and makes it the grid of <paramref name="date"/>, replacing the previous one.
    /// An unplayed previous grid is deleted. With <paramref name="force"/>, a played one is kept but no longer linked to
    /// the date, which voids its plays: they drop out of the archive, stats, leaderboards and share links, and players
    /// get the new grid fresh. Returns how many plays were voided.
    /// </summary>
    /// <exception cref="GridAlreadyPlayedException">The current grid of the date has already been played and
    /// <paramref name="force"/> is false.</exception>
    Task<int> ReplaceForDate(DateOnly date, GridDefinition grid, bool force = false);

    /// <summary>
    /// All restrictions of grids scheduled between <paramref name="from"/> and <paramref name="to"/> (inclusive).
    /// </summary>
    Task<IReadOnlyList<IAnimeRestriction>> GetRestrictionsUsedBetween(DateOnly from, DateOnly to, DateOnly? except = null);

    /// <summary>
    /// Scheduled grids between <paramref name="from"/> and <paramref name="to"/> (inclusive), ordered by date.
    /// </summary>
    Task<IReadOnlyList<ScheduledGrid>> GetSchedule(DateOnly from, DateOnly to);

    /// <summary>
    /// Saves <paramref name="grid"/> as a custom grid: no date, reachable only through its link.
    /// </summary>
    Task SaveCustom(GridDefinition grid, string? name);

    /// <summary>
    /// The custom grid with this id, or null if there is none (a daily grid is not a custom grid).
    /// </summary>
    Task<CustomGrid?> GetCustom(Guid id);

    /// <summary>
    /// All custom grids, newest first.
    /// </summary>
    Task<IReadOnlyList<CustomGrid>> ListCustom();

    /// <summary>
    /// Takes a custom grid down: its link stops working. An unplayed grid is deleted; a played one is kept with its
    /// plays, which stay out of stats either way. Returns false if there is no such custom grid.
    /// </summary>
    Task<bool> DeleteCustom(Guid id);
}
