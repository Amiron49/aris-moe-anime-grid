using Aris.Moe.Anime.Grid.Core.Anime;

namespace Aris.Moe.Anime.Grid.Core.Grid.Restriction;

/// <summary>
/// First aired before the given year. Replaces the single decades before <see cref="ReleaseDecade.FirstGenerated"/> in
/// new grids: few players know enough 1980s or 1990s anime to fill a cell with one of those decades.
/// </summary>
public class ReleasedBefore(int year) : IAnimeRestriction<int, ReleasedBefore.Definition, ReleasedBefore>
{
    /// <summary>
    /// The years new grids use.
    /// </summary>
    public static readonly int[] Generated = [2000];

    public int Config { get; } = year;

    /// <summary>
    /// A year of 0 means unknown and never matches.
    /// </summary>
    public bool Matches(AnimeInfo animeInfo) => animeInfo.Year > 0 && animeInfo.Year < Config;

    public string Explain() => $"Released before {Config}";

    public string Describe() => $"First aired in {Config - 1} or earlier.";

    public static ReleasedBefore Create(int value) => new(value);

    public class Definition : IAnimeRestrictionDefinition<Definition>
    {
        public string Name => "ReleasedBefore";
        public RestrictionValueType RestrictionValueType => RestrictionValueType.Range;
        public RestrictionFamily Family => RestrictionFamily.Time;
        public bool IsDateRelated => true;
    }

    public class ValueProvider : RestrictionRangeValueProvider<Definition>
    {
        public override IComparable GetValue(AnimeInfo animeInfo) => animeInfo.Year;
    }
}
