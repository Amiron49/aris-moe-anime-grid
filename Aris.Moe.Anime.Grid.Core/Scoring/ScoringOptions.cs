namespace Aris.Moe.Anime.Grid.Core.Scoring;

/// <summary>
/// Configuration section "Scoring".
/// </summary>
public class ScoringOptions
{
    public const string SectionName = "Scoring";

    /// <summary>
    /// The share of the obscurity range (0 to 1) used by the anime in the popularity top list. The most popular anime
    /// gets 0, the last one of the list gets this value. Everything outside the list lies between this value and 1.
    /// </summary>
    public double TopListShare { get; set; } = 0.5;

    /// <summary>
    /// Weight of the rating-rank percentile in the fallback estimate. The rest goes to the inverted source-count
    /// percentile.
    /// </summary>
    public double ProxyRankWeight { get; set; } = 0.7;

    /// <summary>
    /// Lowest cell score of each tier.
    /// </summary>
    public int UncommonFrom { get; set; } = 40;
    public int RareFrom { get; set; } = 70;
    public int VeryRareFrom { get; set; } = 90;
}
