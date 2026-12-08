namespace Aris.Moe.Anime.Grid.Core.Players;

/// <summary>
/// A player. Anonymous for now: identified only by the ID in their cookie.
/// </summary>
public record Player(Guid Id, DateTimeOffset CreatedAt, DateTimeOffset LastSeenAt, bool IsAdmin, string? DisplayName);

/// <summary>
/// One grid a player opened, as needed for stats, streaks and the archive.
/// </summary>
/// <param name="Date">The puzzle date, or null for a grid that isn't (or no longer is) a daily puzzle.</param>
/// <param name="CellScores">One entry per cell: the score of a correct answer, or null for an empty cell.</param>
public record PlayerGridSummary(
    Guid GridId,
    Guid GridDefinitionId,
    DateOnly? Date,
    DateTimeOffset CreatedAt,
    bool IsFinished,
    bool GaveUp,
    int GuessCount,
    int?[] CellScores)
{
    public int TotalScore => CellScores.Sum(s => s ?? 0);
    public int Filled => CellScores.Count(s => s != null);
}

/// <summary>
/// Everything stored about a player, for the data export.
/// </summary>
public record PlayerExport(Player Player, PlayerExportGrid[] Grids);

public record PlayerExportGrid(
    Guid GridId,
    DateOnly? Date,
    DateTimeOffset CreatedAt,
    DateTimeOffset? FinishedAt,
    bool GaveUp,
    int GuessCount,
    PlayerExportEntry[] Entries,
    PlayerExportGuess[] Guesses);

public record PlayerExportEntry(int CellIndex, int AnimeId, string AnimeTitle, int CellScore);

public record PlayerExportGuess(int CellIndex, int AnimeId, bool IsCorrect, DateTimeOffset At);

public interface IPlayerRepository
{
    /// <summary>
    /// Creates the player if there is no row yet, and moves <c>LastSeenAt</c> forward when it is older than
    /// <paramref name="touchInterval"/>.
    /// </summary>
    Task Touch(Guid id, DateTimeOffset now, TimeSpan touchInterval);

    Task<Player?> Get(Guid id);

    Task<IReadOnlyList<PlayerGridSummary>> GetGrids(Guid id);

    Task<PlayerExport?> Export(Guid id);

    /// <summary>
    /// Deletes the player with all their grids, entries and guesses. False if there was nothing to delete.
    /// </summary>
    Task<bool> Delete(Guid id);

    /// <summary>
    /// Deletes anonymous players (and their data) not seen since <paramref name="cutoff"/>. Returns how many.
    /// </summary>
    Task<int> DeleteInactive(DateTimeOffset cutoff, CancellationToken ct = default);
}
