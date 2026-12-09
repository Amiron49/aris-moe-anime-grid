using Aris.Moe.Anime.Grid.Core.Anime;

namespace Aris.Moe.Anime.Grid.Core.Grid.Restriction;

/// <summary>
/// Episode count ranges. Single-episode anime aren't a range: that would mostly repeat "Movie".
/// Members are stored by name in saved grids, so a member's meaning never changes; new meanings get new members.
/// </summary>
public enum EpisodeRange
{
    /// <summary>9 to 14 episodes: about one TV season.</summary>
    OneCour,

    /// <summary>15 to 28 episodes: about two TV seasons.</summary>
    TwoCour,

    /// <summary>29 to 99 episodes. No longer generated; kept so older grids still load.</summary>
    Long,

    /// <summary>100 episodes or more.</summary>
    VeryLong,

    /// <summary>50 episodes or more.</summary>
    FiftyPlus
}

public class EpisodeCount(EpisodeRange range) : IAnimeRestriction<EpisodeRange, EpisodeCount.Definition, EpisodeCount>
{
    /// <summary>
    /// The ranges new grids use. <see cref="EpisodeRange.Long"/> is left out.
    /// </summary>
    public static readonly EpisodeRange[] Generated = [EpisodeRange.OneCour, EpisodeRange.TwoCour, EpisodeRange.FiftyPlus, EpisodeRange.VeryLong];

    private const string PerEntry = " Counts this entry only: each season is listed separately.";

    public EpisodeRange Config { get; } = range;

    public bool Matches(AnimeInfo animeInfo) => InRange(Config, animeInfo);

    public string Explain() => Config switch
    {
        EpisodeRange.OneCour => "One cour (9–14 episodes)",
        EpisodeRange.TwoCour => "Two cours (15–28 episodes)",
        EpisodeRange.Long => "29 to 99 episodes",
        EpisodeRange.VeryLong => "100+ episodes",
        EpisodeRange.FiftyPlus => "Long-runner (50+ episodes)",
        _ => throw new ArgumentOutOfRangeException()
    };

    public string Describe() => Config switch
    {
        EpisodeRange.OneCour => "Finished airing with 9 to 14 episodes, about one TV season." + PerEntry,
        EpisodeRange.TwoCour => "Finished airing with 15 to 28 episodes, about two TV seasons." + PerEntry,
        EpisodeRange.Long => "Finished airing with 29 to 99 episodes." + PerEntry,
        EpisodeRange.VeryLong => "Has 100 or more episodes, counting ones still airing." + PerEntry,
        EpisodeRange.FiftyPlus => "Has 50 or more episodes, counting ones still airing." + PerEntry,
        _ => throw new ArgumentOutOfRangeException()
    };

    /// <summary>
    /// Whether the anime is in the range. Bounded ranges only count anime that finished airing, because the count of a
    /// show on air changes with every data update. Open ranges (50+, 100+) count airing shows too: their count only grows.
    /// 0 means unknown and is never in a range.
    /// </summary>
    public static bool InRange(EpisodeRange range, AnimeInfo anime)
    {
        var episodes = anime.Episodes;
        var settled = anime.Status is not (AiringStatus.Ongoing or AiringStatus.Upcoming);
        return range switch
        {
            EpisodeRange.OneCour => settled && episodes is >= 9 and <= 14,
            EpisodeRange.TwoCour => settled && episodes is >= 15 and <= 28,
            EpisodeRange.Long => settled && episodes is >= 29 and <= 99,
            EpisodeRange.VeryLong => episodes >= 100,
            EpisodeRange.FiftyPlus => episodes >= 50,
            _ => false
        };
    }

    public static EpisodeCount Create(EpisodeRange value) => new(value);

    public class Definition : IAnimeRestrictionDefinition<Definition>
    {
        public string Name => "EpisodeCount";
        public RestrictionValueType RestrictionValueType => RestrictionValueType.Specific;
        public RestrictionFamily Family => RestrictionFamily.Length;
    }

    public class ValueProvider : RestrictionSpecificValueProvider<Definition>
    {
        public override IEnumerable<object> GetValue(AnimeInfo animeInfo) =>
            Enum.GetValues<EpisodeRange>().Where(r => InRange(r, animeInfo)).Cast<object>();
    }
}
