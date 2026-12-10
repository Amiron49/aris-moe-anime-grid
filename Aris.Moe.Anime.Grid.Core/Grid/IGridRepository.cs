namespace Aris.Moe.Anime.Grid.Core.Grid;

/// <summary>
/// A grid scheduled for a date.
/// </summary>
public record ScheduledGrid(DateOnly Date, GridDefinition Grid);

/// <summary>
/// A grid an admin made outside the daily schedule. Anyone with its link (which carries <paramref name="Token"/>) can play
/// it. It has no date, so its plays never count for the archive, stats, streaks or leaderboards.
/// </summary>
/// <param name="Name">An optional name, shown to players as the grid's title.</param>
public record UnlistedGrid(Guid Token, GridDefinition Grid, DateTimeOffset CreatedAt, string? Name);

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
    /// Saves <paramref name="grid"/> as an unlisted grid with a new random link token.
    /// </summary>
    Task<UnlistedGrid> SaveUnlisted(GridDefinition grid, string? name);

    /// <summary>
    /// Renames an unlisted grid; a blank name removes it. Returns false if there is no unlisted grid with this ID.
    /// </summary>
    Task<bool> RenameUnlisted(Guid gridDefinitionId, string? name);

    /// <summary>
    /// The unlisted grid with this link token, or null.
    /// </summary>
    Task<UnlistedGrid?> GetUnlisted(Guid token);

    /// <summary>
    /// Every unlisted grid, newest first.
    /// </summary>
    Task<IReadOnlyList<UnlistedGrid>> ListUnlisted();

    /// <summary>
    /// Turns off an unlisted grid's link. An unplayed grid is deleted; a played one stays with its plays (which never
    /// counted anywhere) but can't be opened any more. Returns false if there is no unlisted grid with this ID.
    /// </summary>
    Task<bool> DeleteUnlisted(Guid gridDefinitionId);
}
