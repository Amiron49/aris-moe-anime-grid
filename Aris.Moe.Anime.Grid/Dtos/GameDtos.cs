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
    DateTimeOffset NextGridAt);

public record SetCellRequest(int Index, int AnimeId, DateOnly? Date);

public record SetCellResponse(bool Success, bool Counted, string? ErrorMessage, GridStateDto Grid);

public record GiveUpRequest(DateOnly? Date);

public record RevealExampleDto(int Id, string Title, string? CoverUrl, int Score, RarityTier Tier);

public record RevealCellDto(int Index, int PossibleMatches, RevealExampleDto[] Examples);

/// <summary>
/// A few valid answers per cell, shown after the round.
/// </summary>
public record RevealDto(DateOnly Date, RevealCellDto[] Cells);

/// <summary>
/// One search result. Year is null on grids with a date-related restriction.
/// </summary>
public record AnimeSearchResultDto(int Id, string Title, string? CoverUrl, int? Year);

public record ErrorDto(string Message);
