using Aris.Moe.Anime.Grid.Core.Grid.Restriction;

namespace Aris.Moe.Anime.Grid.Core.Daily;

/// <summary>
/// Configuration section "Restrictions": which restrictions are generated and how often.
/// </summary>
public class RestrictionOptions
{
    public const string SectionName = "Restrictions";

    public int WellKnownPoolSize { get; set; } = 3000;
    public int MinWellKnownMatches { get; set; } = 30;
    /// <summary>
    /// Tags that are never used as Tag restrictions. Empty means the default: the tags BasedOn covers plus Tag.MetaTags.
    /// </summary>
    public string[] ExcludedTags { get; set; } = [];

    /// <summary>
    /// Relative weight per restriction type. Configured keys override the defaults.
    /// </summary>
    public Dictionary<string, double> TypeWeights { get; set; } = new()
    {
        ["Format"] = 3, ["BasedOn"] = 3, ["Tag"] = 3, ["ReleaseDecade"] = 3, ["Top"] = 3,
        ["Popular"] = 2, ["Studio"] = 1, ["Score"] = 1, ["Season"] = 1, ["EpisodeCount"] = 1, ["Producer"] = 0.5
    };

    /// <summary>
    /// Thresholds for "Top N most popular". Empty means the default (100, 250, 500).
    /// </summary>
    public int[] PopularThresholds { get; set; } = [];

    // Arrays have no defaults in the properties because the configuration binder appends to existing arrays.
    public string[] EffectiveExcludedTags => ExcludedTags.Length > 0 ? ExcludedTags : Tag.DefaultExcludedTags;
    public int[] EffectivePopularThresholds => PopularThresholds.Length > 0 ? PopularThresholds : [100, 250, 500];
}
