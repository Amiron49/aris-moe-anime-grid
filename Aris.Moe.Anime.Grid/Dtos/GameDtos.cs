using Aris.Moe.Anime.Grid.Core.Scoring;

namespace Aris.Moe.Anime.Grid.Dtos;

/// <summary>
/// A column or row requirement as shown to players.
/// </summary>
public record RestrictionDto(string Label, string Description);

/// <summary>
/// An anime as shown in a filled cell: no tags, studios or ratings.
/// </summary>
public record AnimeDto(int Id, string Title, string? CoverUrl);

/// <summary>
/// One cell of the player's grid. Index runs row by row: index = row * size + column.
/// </summary>
/// <param name="PossibleMatches">How many anime fit this cell's row and column (not which ones).</param>
public record CellDto(int Index, AnimeDto? Anime, int? Score, RarityTier? Tier, bool IsPlaceholder, int PossibleMatches);

/// <summary>
/// The player's state of a day's grid, or of an unlisted grid.
/// </summary>
/// <param name="Date">The puzzle date; null for an unlisted grid.</param>
/// <param name="ShareId">The ID of the result's share link once finished; always null for an unlisted grid.</param>
/// <param name="UnlistedId">For an unlisted grid, the ID from its link (the grid's link is /g/{UnlistedId}); otherwise
/// null.</param>
/// <param name="UnlistedName">The unlisted grid's name, shown as its title; null if it has none.</param>
/// <param name="PracticeExpiresAt">For a practice grid (an unlisted grid a player made, with the link
/// /g/{UnlistedId} like a special grid), when it is deleted with every play of it; otherwise null.</param>
/// <param name="GuessCount">Every counted guess, right or wrong.</param>
/// <param name="MistakeCount">Wrong guesses: <paramref name="GuessCount"/> minus the filled cells.</param>
public record GridStateDto(
    DateOnly? Date,
    int Size,
    RestrictionDto[] Columns,
    RestrictionDto[] Rows,
    CellDto[] Cells,
    int GuessCount,
    int MistakeCount,
    bool IsFinished,
    bool GaveUp,
    int TotalScore,
    int MaxScore,
    bool IsDateRelated,
    DateOnly Today,
    DateTimeOffset NextGridAt,
    string? ShareId = null,
    string? UnlistedId = null,
    string? UnlistedName = null,
    DateTimeOffset? PracticeExpiresAt = null);

/// <param name="Date">The puzzle date (today if none is given). Ignored when <paramref name="Unlisted"/> is set.</param>
/// <param name="Unlisted">The ID from an unlisted grid's link (a special or a practice grid), to play that grid
/// instead of a day's.</param>
public record SetCellRequest(int Index, int AnimeId, DateOnly? Date, string? Unlisted = null);

/// <param name="Unlisted">The ID from the practice grid's link. Only practice grids let picks be removed.</param>
public record ClearCellRequest(int Index, string Unlisted);

public record SetCellResponse(bool Success, bool Counted, string? ErrorMessage, GridStateDto Grid);

/// <param name="Date">The puzzle date (today if none is given). Ignored when <paramref name="Unlisted"/> is set.</param>
/// <param name="Unlisted">The ID from an unlisted grid's link (a special or a practice grid).</param>
public record GiveUpRequest(DateOnly? Date, string? Unlisted = null);

/// <summary>
/// One valid answer for a cell, with the score and tier it would have earned as a guess.
/// </summary>
/// <param name="Obscure">Whether this is one of the most obscure answers (the best picks) rather than one of the best-known (the worst picks). Always false when the cell has 5 or fewer answers, as they are all shown.</param>
/// <param name="MalId">The anime's MyAnimeList ID, for a link to its page, or null if it has none.</param>
/// <param name="AniListId">The anime's AniList ID, for a link to its page, or null if it has none.</param>
public record RevealExampleDto(int Id, string Title, string? CoverUrl, int Score, RarityTier Tier, bool Obscure, int? MalId,
    int? AniListId);

public record RevealCellDto(int Index, int PossibleMatches, RevealExampleDto[] Examples);

/// <summary>
/// A few valid answers per cell, shown after the round.
/// </summary>
/// <param name="Date">The puzzle date; null for an unlisted grid.</param>
public record RevealDto(DateOnly? Date, RevealCellDto[] Cells);

/// <summary>
/// One search result. Year is null on grids with a date-related restriction.
/// </summary>
public record AnimeSearchResultDto(int Id, string Title, string? CoverUrl, int? Year);

public record ErrorDto(string Message);

/// <summary>
/// One cell of a shared result. <paramref name="Anime"/> is only filled in for a viewer who finished that day's grid themselves (or played this one).
/// </summary>
public record SharedCellDto(int Index, int? Score, RarityTier? Tier, AnimeDto? Anime);

/// <summary>
/// A finished grid as anyone with its share link sees it: no anime unless <paramref name="Revealed"/>.
/// </summary>
/// <param name="PlayerName">The player's display name if they have an account, otherwise null.</param>
/// <param name="Revealed">Whether the cells carry the anime: the viewer finished this day's grid or played this one.</param>
/// <param name="IsMine">Whether the viewer played this grid.</param>
/// <param name="CanPlay">Whether the viewer can still play this day's grid (they haven't finished it).</param>
public record SharedResultDto(
    DateOnly Date,
    string? PlayerName,
    int Size,
    RestrictionDto[] Columns,
    RestrictionDto[] Rows,
    SharedCellDto[] Cells,
    int GuessCount,
    int MistakeCount,
    bool GaveUp,
    int TotalScore,
    int MaxScore,
    bool Revealed,
    bool IsMine,
    bool CanPlay,
    bool IsToday);

/// <param name="Version">The running release, like 2026.12.08.1, or "dev" for local builds.</param>
public record VersionDto(string Version);

/// <summary>
/// A practice grid the player made: playable at /g/{LinkId} (like a special grid) until <paramref name="ExpiresAt"/>, then deleted with
/// every play of it. It never counts for the archive, stats, streaks or leaderboards.
/// </summary>
/// <param name="Filled">Cells the player has filled so far.</param>
/// <param name="Slots">Cells in the grid.</param>
/// <param name="Score">The player's score so far.</param>
public record PracticeGridDto(
    string LinkId,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    int Filled,
    int Slots,
    bool IsFinished,
    int Score);

/// <param name="Grids">The player's practice grids, newest first.</param>
/// <param name="MaxGrids">How many one player can have at once; 0 if there is no limit.</param>
/// <param name="LifetimeHours">How long a practice grid lasts.</param>
/// <param name="Enabled">Whether new practice grids can be made right now.</param>
public record PracticeOverviewDto(PracticeGridDto[] Grids, int MaxGrids, int LifetimeHours, bool Enabled);
