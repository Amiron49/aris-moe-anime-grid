namespace Aris.Moe.Anime.Grid.Dtos;

public record AdminRestrictionDto(string Type, string Identity, string Label, string Description);

/// <param name="Difficulty">How hard the cell is, 0 (trivial) to 100: how obscure its best-known answers are, and a little
/// how few answers it has.</param>
public record AdminCellPreviewDto(int Index, int PossibleMatches, int Difficulty);

/// <summary>
/// A scheduled grid with how many anime match each cell.
/// </summary>
/// <param name="Difficulty">How hard the whole grid is, 0 to 100: mostly the mean of its cells, partly its easiest
/// cell.</param>
public record AdminDailyPreviewDto(
    DateOnly Date,
    Guid GridId,
    bool HasBeenPlayed,
    AdminRestrictionDto[] Columns,
    AdminRestrictionDto[] Rows,
    AdminCellPreviewDto[] Cells,
    AdminPuzzleStatsDto Stats,
    int Difficulty);

/// <summary>
/// How a daily grid has been played so far.
/// </summary>
/// <param name="AverageScore">Over finished grids where the player didn't give up; null if there are none.</param>
public record AdminPuzzleStatsDto(int Players, int Finished, int GaveUp, double? AverageScore, double? AverageGuesses);

/// <summary>
/// The launch cutoff.
/// </summary>
/// <param name="FirstVisibleDate">The first puzzle date players can see; earlier grids are hidden from play, the
/// archive, leaderboards, stats and share links. Null shows every date.</param>
public record AdminLaunchCutoffDto(DateOnly? FirstVisibleDate);

/// <summary>
/// Numbers about the whole instance.
/// </summary>
/// <param name="Active7Days">Players seen in the last 7 days (to the day: last-seen is updated at most daily).</param>
/// <param name="ScheduledUntil">The last date that has a grid, or null if none is scheduled from today on.</param>
/// <param name="DiscordPending">Discord posts waiting to be sent.</param>
/// <param name="DiscordFailed">Discord posts that gave up in the last 7 days.</param>
public record AdminStatsDto(
    DateOnly Today,
    int Players,
    int Accounts,
    int Guests,
    int Admins,
    int Active7Days,
    int Active30Days,
    int NewPlayers7Days,
    int NewAccounts7Days,
    int GridsPlayed,
    int GridsFinished,
    int Guesses,
    int AnimeCount,
    DateOnly? ScheduledUntil,
    int DiscordLinks,
    int DiscordServers,
    int DiscordPending,
    int DiscordFailed,
    AdminDayStatsDto[] Days);

/// <summary>
/// The daily grid of one date and how it was played.
/// </summary>
public record AdminDayStatsDto(DateOnly Date, AdminPuzzleStatsDto Stats);

public enum AdminPlayerFilter
{
    Accounts,
    Guests,
    Admins,
    All
}

/// <summary>
/// One page of players, most recently seen first.
/// </summary>
public record AdminPlayerListDto(int Total, int Page, int PageSize, AdminPlayerDto[] Players);

/// <param name="HasAccount">False for an anonymous guest.</param>
/// <param name="Logins">AniList, MyAnimeList.</param>
/// <param name="IsMe">The admin looking at the list.</param>
public record AdminPlayerDto(
    Guid Id,
    string? DisplayName,
    bool HasAccount,
    bool IsAdmin,
    bool IsMe,
    DateTimeOffset CreatedAt,
    DateTimeOffset LastSeenAt,
    int GridsPlayed,
    int GridsFinished,
    int Passkeys,
    string[] Logins,
    string? DiscordUsername);

public record AdminSetAdminRequest(bool IsAdmin);

/// <summary>
/// A grid made outside the daily schedule, playable by anyone with its link. Its plays never count for the archive,
/// stats, streaks or leaderboards.
/// </summary>
/// <param name="LinkId">The secret part of the grid's link: /g/{LinkId}.</param>
/// <param name="Name">An optional name, shown to players as the grid's title.</param>
/// <param name="Difficulty">How hard the whole grid is, 0 to 100, as for daily grids.</param>
public record AdminUnlistedGridDto(
    Guid GridId,
    string LinkId,
    DateTimeOffset CreatedAt,
    string? Name,
    AdminRestrictionDto[] Columns,
    AdminRestrictionDto[] Rows,
    AdminCellPreviewDto[] Cells,
    AdminPuzzleStatsDto Stats,
    int Difficulty);

/// <summary>
/// A generated grid that isn't stored yet. It is forgotten after an hour or a restart unless an admin keeps it, as a
/// day's grid or a special grid.
/// </summary>
/// <param name="DraftId">What to pass to keep it.</param>
/// <param name="Difficulty">How hard the whole grid is, 0 to 100, as for daily grids.</param>
public record AdminGridDraftDto(
    Guid DraftId,
    AdminRestrictionDto[] Columns,
    AdminRestrictionDto[] Rows,
    AdminCellPreviewDto[] Cells,
    int Difficulty);

/// <param name="DraftId">The draft to save, from generating one.</param>
/// <param name="Name">An optional name, at most 100 characters, shown to players as the grid's title.</param>
public record AdminCreateUnlistedGridRequest(Guid DraftId, string? Name);

/// <param name="Name">The new name, at most 100 characters; empty removes it.</param>
public record AdminRenameUnlistedGridRequest(string? Name);
