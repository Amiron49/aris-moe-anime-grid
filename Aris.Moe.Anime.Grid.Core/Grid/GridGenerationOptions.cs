namespace Aris.Moe.Anime.Grid.Core.Grid;

/// <summary>
/// Inputs for <see cref="GridDefinition.Generate(Aris.Moe.Anime.Grid.Core.Anime.AnimeInfo[], GridGenerationOptions)"/>.
/// </summary>
public class GridGenerationOptions
{
    /// <summary>
    /// Side length of the square grid.
    /// </summary>
    public int Size { get; set; } = 3;

    /// <summary>
    /// Every cell must have at least this many matching anime.
    /// </summary>
    public int MinMatchesPerCell { get; set; } = 50;

    /// <summary>
    /// Every cell may have at most this many matching anime.
    /// </summary>
    public int MaxMatchesPerCell { get; set; } = 1000;

    public int MaxAttempts { get; set; } = 250;

    /// <summary>
    /// How many candidates one attempt may look at before it gives up and reshuffles. Keeps a bad order from searching
    /// for minutes.
    /// </summary>
    public int MaxStepsPerAttempt { get; set; } = 20_000;

    /// <summary>
    /// The grid minimum is <see cref="MinMatchesPerCell"/> minus a random amount with this mean (exponential, so small
    /// drops are common and big ones rare). 0 keeps the minimum fixed.
    /// </summary>
    public double MinMatchesFuzzMean { get; set; }

    /// <summary>
    /// The random drop never takes the grid minimum below this.
    /// </summary>
    public int MinMatchesFloor { get; set; } = 30;

    /// <summary>
    /// At most this many cells per grid may have fewer than <see cref="MinMatchesPerCell"/> anime.
    /// </summary>
    public int MaxLowCells { get; set; } = 2;

    /// <summary>
    /// Popular Knowledge Boost per restriction, keyed by type ("Popular") or exact identity ("Popular:100", "Score:9").
    /// A factor below 1 lowers the minimum of cells with that clue to <c>grid minimum × factor</c>, because its answers
    /// are things most players know. Of two clues the lower factor counts.
    /// </summary>
    public IReadOnlyDictionary<string, double> PopularKnowledgeBoosts { get; set; } = new Dictionary<string, double>();

    /// <summary>
    /// Restrictions (by type or identity) that cancel any boost in their cells, such as "outside the top 500": the
    /// opposite of popular knowledge.
    /// </summary>
    public IReadOnlyCollection<string> NoBoost { get; set; } = [];

    /// <summary>
    /// No boost takes a cell below this many anime.
    /// </summary>
    public int AbsoluteMinMatches { get; set; } = 5;

    /// <summary>
    /// Threshold of the "outside the top N most popular" restriction. Only used while popularity data is loaded.
    /// 0 turns it off.
    /// </summary>
    public int UnpopularThreshold { get; set; } = 500;

    /// <summary>
    /// Restrictions used recently (compared by <see cref="IAnimeRestriction.Identity"/>). They are not used again.
    /// </summary>
    public IReadOnlyCollection<IAnimeRestriction> RecentlyUsed { get; set; } = [];

    /// <summary>
    /// At most this many <c>Tag</c> restrictions per grid.
    /// </summary>
    public int MaxTagsPerGrid { get; set; } = 3;

    /// <summary>
    /// Relative weight of each restriction type (by definition name). Types with a higher weight show up more often.
    /// Missing types get <see cref="DefaultTypeWeight"/>; a weight of 0 or less disables the type.
    /// </summary>
    public IReadOnlyDictionary<string, double> TypeWeights { get; set; } = new Dictionary<string, double>();

    public double DefaultTypeWeight { get; set; } = 1;

    /// <summary>
    /// Tags that are never used as <c>Tag</c> restrictions.
    /// </summary>
    public IReadOnlyCollection<string> ExcludedTags { get; set; } = Restriction.Tag.DefaultExcludedTags;

    /// <summary>
    /// A tag or studio is only used if at least this many anime of the well-known pool have it.
    /// 0 disables the quality filter.
    /// </summary>
    public int MinWellKnownMatches { get; set; } = 30;

    /// <summary>
    /// Size of the well-known pool when no popularity data is available: the top N anime by rating rank.
    /// </summary>
    public int WellKnownPoolSize { get; set; } = 3000;

    /// <summary>
    /// Thresholds for the "Top N most popular" restriction. Only used while popularity data is loaded.
    /// </summary>
    public IReadOnlyCollection<int> PopularThresholds { get; set; } = [100, 250, 500];

    public IReadOnlyCollection<double> ScoreThresholds { get; set; } = [6.0, 6.5, 7.0, 7.5, 8.0, 8.5, 9.0];

    public IReadOnlyCollection<int> TopThresholds { get; set; } = [10, 50, 100, 250, 500, 1000];

    /// <summary>
    /// Nerfed clues: identity (<see cref="IAnimeRestriction.Identity"/>) to the chance, 0 to 1, that the clue is left out
    /// of the candidates of one generation. 0.5 makes it show up half as often, 1 bans it.
    /// </summary>
    public IReadOnlyDictionary<string, double> Nerfs { get; set; } = new Dictionary<string, double>();

    public Random Random { get; set; } = Random.Shared;
}
