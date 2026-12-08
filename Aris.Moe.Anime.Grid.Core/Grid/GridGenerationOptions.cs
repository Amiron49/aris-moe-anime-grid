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

    public Random Random { get; set; } = Random.Shared;
}
