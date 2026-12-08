namespace Aris.Moe.Anime.Grid.Core.Scoring;

/// <summary>
/// Score of each cell (null if empty) and the total.
/// </summary>
public record GridScore(int?[] Cells, int Total);

public enum RarityTier
{
    Common,
    Uncommon,
    Rare,
    VeryRare
}
