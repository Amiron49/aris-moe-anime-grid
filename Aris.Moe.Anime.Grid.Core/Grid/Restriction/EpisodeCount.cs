using Aris.Moe.Anime.Grid.Core.Anime;

namespace Aris.Moe.Anime.Grid.Core.Grid.Restriction;

/// <summary>
/// Episode count ranges. Single-episode anime aren't a bucket: that would mostly repeat "Movie".
/// </summary>
public enum EpisodeRange
{
    /// <summary>9 to 14 episodes: about one TV season.</summary>
    OneCour,

    /// <summary>15 to 28 episodes: about two TV seasons.</summary>
    TwoCour,

    /// <summary>29 to 99 episodes.</summary>
    Long,

    /// <summary>100 episodes or more.</summary>
    VeryLong
}

public class EpisodeCount(EpisodeRange range) : IAnimeRestriction<EpisodeRange, EpisodeCount.Definition, EpisodeCount>
{
    public EpisodeRange Config { get; } = range;

    public bool Matches(AnimeInfo animeInfo) => RangeOf(animeInfo.Episodes) == Config;

    public string Explain() => Config switch
    {
        EpisodeRange.OneCour => "9 to 14 episodes",
        EpisodeRange.TwoCour => "15 to 28 episodes",
        EpisodeRange.Long => "29 to 99 episodes",
        EpisodeRange.VeryLong => "100+ episodes",
        _ => throw new ArgumentOutOfRangeException()
    };

    public string Describe() => Config switch
    {
        EpisodeRange.OneCour => "Has 9 to 14 episodes, about one TV season.",
        EpisodeRange.TwoCour => "Has 15 to 28 episodes, about two TV seasons.",
        EpisodeRange.Long => "Has 29 to 99 episodes.",
        EpisodeRange.VeryLong => "Has 100 or more episodes.",
        _ => throw new ArgumentOutOfRangeException()
    };

    public static EpisodeRange? RangeOf(int episodes) => episodes switch
    {
        >= 9 and <= 14 => EpisodeRange.OneCour,
        >= 15 and <= 28 => EpisodeRange.TwoCour,
        >= 29 and <= 99 => EpisodeRange.Long,
        >= 100 => EpisodeRange.VeryLong,
        _ => null
    };

    public static EpisodeCount Create(EpisodeRange value) => new(value);

    public class Definition : IAnimeRestrictionDefinition<Definition>
    {
        public string Name => "EpisodeCount";
        public RestrictionValueType RestrictionValueType => RestrictionValueType.Specific;
        public RestrictionFamily Family => RestrictionFamily.Length;
    }

    public class ValueProvider : RestrictionSpecificValueProvider<Definition>
    {
        public override IEnumerable<object> GetValue(AnimeInfo animeInfo)
        {
            if (RangeOf(animeInfo.Episodes) is { } range)
                yield return range;
        }
    }
}
