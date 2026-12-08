namespace Aris.Moe.Anime.Grid.Rendering;

/// <summary>
/// Everything needed to draw a finished (or given up) grid. Cells are row by row, <c>Columns.Length</c> per row.
/// </summary>
/// <param name="Heading">Shown above the grid, for example "Anime Grid 2026-12-08".</param>
/// <param name="Footer">Shown below the grid, for example "Score 412 · 2 mistakes · anime-grid.aris.moe".</param>
public record GridImage(string Heading, string[] Columns, string[] Rows, GridImageCell[] Cells, string Footer);

/// <param name="Title">
/// The anime in this cell, or null for an empty cell. A cell with no title but a score and tier is a filled cell drawn
/// without spoiling its anime: just the tier colour and the score.
/// </param>
public record GridImageCell(string? Title, string? CoverUrl, int? Score, GridImageTier? Tier);

public enum GridImageTier
{
    Common,
    Uncommon,
    Rare,
    VeryRare
}

public interface IGridImageRenderer
{
    Task<byte[]> RenderPng(GridImage grid, CancellationToken ct);
}

/// <summary>
/// Cover images by URL. Returns null when an image can't be loaded; the cell is then drawn without it.
/// </summary>
public interface ICoverSource
{
    Task<byte[]?> Get(string url, CancellationToken ct);
}
