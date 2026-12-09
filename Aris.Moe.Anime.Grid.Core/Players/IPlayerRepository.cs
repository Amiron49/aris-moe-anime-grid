using Aris.Moe.Anime.Grid.Core.Anime;

namespace Aris.Moe.Anime.Grid.Core.Players;

/// <summary>
/// A player, identified by the ID in their cookie. A player with an account can sign in again on another device.
/// </summary>
/// <param name="TitleLanguage">Which anime titles they want to see, null if they never picked.</param>
public record Player(
    Guid Id,
    DateTimeOffset CreatedAt,
    DateTimeOffset LastSeenAt,
    bool IsAdmin,
    string? DisplayName,
    TitleLanguage? TitleLanguage = null);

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
public record PlayerExport(Player Player, PlayerExportGrid[] Grids, PlayerExportDiscord? Discord = null);

/// <summary>
/// The Discord account linked to the player, and the servers they asked to have their results posted in.
/// </summary>
public record PlayerExportDiscord(string UserId, string Username, DateTimeOffset LinkedAt, string[] AutopostServerIds);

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

/// <summary>
/// What happened to the grids of a player that was merged into an account.
/// </summary>
/// <param name="Moved">Grids now owned by the account.</param>
/// <param name="Dropped">Grids deleted because the account already had a better grid for the same puzzle.</param>
public record MergeResult(int Moved, int Dropped);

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
    /// Deletes the player with all their grids, entries, guesses and their account. False if there was nothing to delete.
    /// </summary>
    Task<bool> Delete(Guid id);

    /// <summary>
    /// Moves the grids of <paramref name="from"/> to <paramref name="into"/> and deletes <paramref name="from"/>. Where
    /// both have a grid for the same puzzle, the finished one is kept, or the higher score if both are finished. The
    /// title language of <paramref name="from"/> carries over if <paramref name="into"/> never picked one.
    /// </summary>
    Task<MergeResult> Merge(Guid from, Guid into);

    /// <summary>
    /// Sets the name shown on leaderboards. Null removes it.
    /// </summary>
    Task SetDisplayName(Guid id, string? displayName);

    /// <summary>
    /// Sets which anime titles the player wants to see. The player row must exist.
    /// </summary>
    Task SetTitleLanguage(Guid id, TitleLanguage titleLanguage);

    /// <summary>
    /// Whether another player already uses this display name (ignoring case).
    /// </summary>
    Task<bool> IsDisplayNameTaken(string displayName, Guid except);

    /// <summary>
    /// Deletes anonymous players (and their data) not seen since <paramref name="cutoff"/>. Returns how many.
    /// </summary>
    Task<int> DeleteInactive(DateTimeOffset cutoff, CancellationToken ct = default);
}
