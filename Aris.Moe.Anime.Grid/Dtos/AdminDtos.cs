namespace Aris.Moe.Anime.Grid.Dtos;

public record AdminRestrictionDto(string Type, string Identity, string Label, string Description);

public record AdminCellPreviewDto(int Index, int PossibleMatches);

/// <summary>
/// A scheduled grid with how many anime match each cell.
/// </summary>
public record AdminDailyPreviewDto(
    DateOnly Date,
    Guid GridId,
    bool HasBeenPlayed,
    AdminRestrictionDto[] Columns,
    AdminRestrictionDto[] Rows,
    AdminCellPreviewDto[] Cells);
