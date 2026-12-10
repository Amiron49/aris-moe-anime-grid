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
    /// Points for the most popular anime (obscurity 0). Every correct answer scores at least this.
    /// </summary>
    public int MinCellScore { get; set; } = 25;

    /// <summary>
    /// Points for the most obscure anime (obscurity 1). Cells score MinCellScore + (MaxCellScore - MinCellScore) * obscurity.
    /// </summary>
    public int MaxCellScore { get; set; } = 75;

    /// <summary>
    /// Lowest rarity (round(100 * obscurity), 0 to 100) of each tier. Tiers follow rarity, not cell points, so they stay
    /// put when <see cref="MinCellScore"/> or <see cref="MaxCellScore"/> change.
    /// </summary>
    public int UncommonFrom { get; set; } = 40;
    public int RareFrom { get; set; } = 70;
    public int VeryRareFrom { get; set; } = 90;

    /// <summary>
    /// How many distinct anime the admin score recalculation handles per batch. Each batch is looked up first and then
    /// written in one short transaction, so memory and write locks stay small.
    /// </summary>
    public int RecalculationBatchSize { get; set; } = 100;

    /// <summary>
    /// Pause after each anime the recalculation had to look up on AniList, to stay well under its rate limit.
    /// </summary>
    public TimeSpan RecalculationLookupDelay { get; set; } = TimeSpan.FromSeconds(2);
}
