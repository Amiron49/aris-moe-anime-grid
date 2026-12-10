using Aris.Moe.Anime.Grid.Core.Anime;

namespace Aris.Moe.Anime.Grid.Core.Grid;

/// <summary>
/// How hard a cell or grid is, from 0 (trivial) to 1 (as hard as it gets). A player only needs one answer per cell and
/// will reach for the best-known one, so a cell is hard when even its best-known answers are obscure, and a little harder
/// still when it has few answers at all.
/// </summary>
public static class GridDifficulty
{
    /// <summary>
    /// <c>(1 - CountWeight) × mean obscurity of the KnownAnswers best-known matches + CountWeight × (1 - ln n / ln max)</c>.
    /// A cell without matches is 1.
    /// </summary>
    /// <param name="matches">Every anime that fits the cell.</param>
    /// <param name="obscurity">0 (everyone knows it) to 1 (almost nobody does).</param>
    /// <param name="maxMatches">A cell with this many matches or more gets nothing from the count part.</param>
    public static double Cell(IEnumerable<AnimeInfo> matches, Func<AnimeInfo, double> obscurity, HardestGridOptions options,
        int maxMatches)
    {
        var values = matches.Select(obscurity).ToList();
        if (values.Count == 0)
            return 1;

        var known = values.Order().Take(Math.Max(1, options.KnownAnswers)).Average();

        var count = maxMatches <= 1
            ? 0
            : Math.Clamp(1 - Math.Log(values.Count) / Math.Log(maxMatches), 0, 1);

        var weight = Math.Clamp(options.CountWeight, 0, 1);
        return Math.Clamp((1 - weight) * known + weight * count, 0, 1);
    }

    /// <summary>
    /// <c>(1 - EasiestCellWeight) × mean + EasiestCellWeight × easiest cell</c>, so one give-away cell drags the grid
    /// down. 0 for an empty grid.
    /// </summary>
    public static double Grid(IReadOnlyCollection<double> cells, HardestGridOptions options)
    {
        if (cells.Count == 0)
            return 0;

        var weight = Math.Clamp(options.EasiestCellWeight, 0, 1);
        return (1 - weight) * cells.Average() + weight * cells.Min();
    }
}

/// <summary>
/// Settings for the "hardest" grid mode (<see cref="GridDefinition.GenerateHardest"/>) and for
/// <see cref="GridDifficulty"/>. Bound from <c>DailyPuzzle:Hardest</c>.
/// </summary>
public class HardestGridOptions
{
    /// <summary>
    /// How many of a cell's best-known answers count toward its difficulty.
    /// </summary>
    public int KnownAnswers { get; set; } = 3;

    /// <summary>
    /// Share of a cell's difficulty that comes from how few answers it has (the rest is how obscure its best-known
    /// answers are).
    /// </summary>
    public double CountWeight { get; set; } = 0.25;

    /// <summary>
    /// Share of a grid's difficulty that comes from its easiest cell (the rest is the mean of all cells).
    /// </summary>
    public double EasiestCellWeight { get; set; } = 0.25;

    /// <summary>
    /// How many valid grids the random phase collects before the hardest of them are improved.
    /// </summary>
    public int SampleGrids { get; set; } = 40;

    /// <summary>
    /// How many of the sampled grids are improved clue by clue.
    /// </summary>
    public int Seeds { get; set; } = 3;

    /// <summary>
    /// Per seed, at most this many rounds of swapping one clue for a harder one.
    /// </summary>
    public int MaxImprovementRounds { get; set; } = 8;
}
