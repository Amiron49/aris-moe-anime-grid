using Aris.Moe.Anime.Grid.Core.Scoring;

namespace Aris.Moe.Anime.Grid.Dtos;

/// <summary>
/// A column or row requirement as shown to players.
/// </summary>
public record RestrictionDto(string Label, string Description);

/// <summary>
/// An anime as shown in a filled cell: no tags, studios or ratings.
/// </summary>
/// <param name="Title">The main title, usually romaji. Title clues are judged on this one.</param>
/// <param name="EnglishTitle">The official English title, if known. The player may pick it for display.</param>
/// <param name="JapaneseTitle">The Japanese title, if known. The player may pick it for display.</param>
public record AnimeDto(int Id, string Title, string? CoverUrl, string? EnglishTitle = null, string? JapaneseTitle = null);

/// <summary>
/// One cell of the player's grid. Index runs row by row: index = row * size + column.
/// </summary>
/// <param name="PossibleMatches">How many anime fit this cell's row and column (not which ones).</param>
public record CellDto(int Index, AnimeDto? Anime, int? Score, RarityTier? Tier, bool IsPlaceholder, int PossibleMatches);

/// <summary>
/// The player's state of a day's grid.
/// </summary>
/// <param name="GuessCount">Every counted guess, right or wrong.</param>
/// <param name="MistakeCount">Wrong guesses: <paramref name="GuessCount"/> minus the filled cells.</param>
public record GridStateDto(
    DateOnly Date,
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
    string? ShareId = null);

public record SetCellRequest(int Index, int AnimeId, DateOnly? Date);

public record SetCellResponse(bool Success, bool Counted, string? ErrorMessage, GridStateDto Grid);

public record GiveUpRequest(DateOnly? Date);

/// <param name="Title">The main title, usually romaji. See <see cref="AnimeDto"/> for the others.</param>
public record RevealExampleDto(
    int Id,
    string Title,
    string? CoverUrl,
    int Score,
    RarityTier Tier,
    string? EnglishTitle = null,
    string? JapaneseTitle = null);

public record RevealCellDto(int Index, int PossibleMatches, RevealExampleDto[] Examples);

/// <summary>
/// A few valid answers per cell, shown after the round.
/// </summary>
public record RevealDto(DateOnly Date, RevealCellDto[] Cells);

/// <summary>
/// One search result. Year is null on grids with a date-related restriction.
/// </summary>
/// <param name="Title">The main title, usually romaji. See <see cref="AnimeDto"/> for the others.</param>
public record AnimeSearchResultDto(
    int Id,
    string Title,
    string? CoverUrl,
    int? Year,
    string? EnglishTitle = null,
    string? JapaneseTitle = null);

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
