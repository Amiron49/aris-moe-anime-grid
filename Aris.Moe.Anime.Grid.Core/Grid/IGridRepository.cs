namespace Aris.Moe.Anime.Grid.Core.Grid;

/// <summary>
/// A grid scheduled for a date.
/// </summary>
public record ScheduledGrid(DateOnly Date, GridDefinition Grid);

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
    /// Saves <paramref name="grid"/> and makes it the grid of <paramref name="date"/>, replacing the previous one.
    /// </summary>
    /// <exception cref="GridAlreadyPlayedException">The current grid of the date has already been played.</exception>
    Task ReplaceForDate(DateOnly date, GridDefinition grid);

    /// <summary>
    /// All restrictions of grids scheduled between <paramref name="from"/> and <paramref name="to"/> (inclusive).
    /// </summary>
    Task<IReadOnlyList<IAnimeRestriction>> GetRestrictionsUsedBetween(DateOnly from, DateOnly to, DateOnly? except = null);

    /// <summary>
    /// Scheduled grids between <paramref name="from"/> and <paramref name="to"/> (inclusive), ordered by date.
    /// </summary>
    Task<IReadOnlyList<ScheduledGrid>> GetSchedule(DateOnly from, DateOnly to);
}
