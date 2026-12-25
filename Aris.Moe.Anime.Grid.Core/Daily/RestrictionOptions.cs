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
    /// <remarks>A type's weight is shared by all its candidates, so "Tag 6" makes the tag type as a whole twice as likely
    /// as "Format 3", however many tags there are. A weight of 0 turns a type off for new grids; grids that already have one still load and grade.
    /// Producer is off by default.</remarks>
    public Dictionary<string, double> TypeWeights { get; set; } = new()
    {
        ["Tag"] = 6, ["Format"] = 3, ["BasedOn"] = 3, ["ReleaseDecade"] = 3, ["ReleasedBefore"] = 1, ["Top"] = 3,
        ["EpisodeCount"] = 2, ["Popular"] = 2, ["TitleTrait"] = 1.5, ["Unpopular"] = 1, ["TitleStartsWith"] = 1,
        ["Studio"] = 1, ["Score"] = 1, ["Producer"] = 0
    };

    /// <summary>
    /// Popular Knowledge Boost per clue, keyed by exact identity ("Popular:100", "Score:9") or type ("Popular"). A cell's
    /// minimum is the grid minimum times the lower boost of its two clues. Configured keys override the defaults.
    /// </summary>
    public Dictionary<string, double> PopularKnowledgeBoosts { get; set; } = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Popular:100"] = 0.1, ["Popular:250"] = 0.3, ["Popular:500"] = 0.5,
        ["Top:10"] = 0.1, ["Top:50"] = 0.2, ["Top:100"] = 0.4, ["Top:250"] = 0.7,
        ["Score:9"] = 0.2, ["Score:8.5"] = 0.5
    };

    /// <summary>
    /// Clues (type or identity) that cancel any boost in their cells. Empty means the default: "Unpopular".
    /// </summary>
    public string[] NoBoost { get; set; } = [];

    /// <summary>
    /// "Outside the top N most popular". 0 turns it off.
    /// </summary>
    public int UnpopularThreshold { get; set; } = 500;

    /// <summary>
    /// Thresholds for "Top N most popular". Empty means the default (100, 250, 500).
    /// </summary>
    public int[] PopularThresholds { get; set; } = [];

    // Arrays have no defaults in the properties because the configuration binder appends to existing arrays.
    public string[] EffectiveExcludedTags => ExcludedTags.Length > 0 ? ExcludedTags : Tag.DefaultExcludedTags;
    public int[] EffectivePopularThresholds => PopularThresholds.Length > 0 ? PopularThresholds : [100, 250, 500];
    public string[] EffectiveNoBoost => NoBoost.Length > 0 ? NoBoost : ["Unpopular"];
}
