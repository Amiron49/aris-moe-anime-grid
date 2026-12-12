using Aris.Moe.Anime.Grid.Core.Anime;

namespace Aris.Moe.Anime.Grid.Core.Grid.Restriction;

/// <summary>
/// First aired in the given decade. Only decades from <see cref="FirstGenerated"/> on are used in new grids; earlier ones
/// still load and grade so older grids keep working. <see cref="ReleasedBefore"/> covers the years before.
/// </summary>
public class ReleaseDecade(int decade) : IAnimeRestriction<int, ReleaseDecade.Definition, ReleaseDecade>
{
    /// <summary>
    /// The first decade new grids use.
    /// </summary>
    public const int FirstGenerated = 2000;

    public int Config { get; } = decade;

    public bool Matches(AnimeInfo animeInfo) => animeInfo.Year >= Config && animeInfo.Year < Config + 10;

    public string Explain() => $"Released in the {Config}s";

    public string Describe() => $"First aired between {Config} and {Config + 9}.";

    public static ReleaseDecade Create(int value) => new(value);

    public class Definition : IAnimeRestrictionDefinition<Definition>
    {
        public string Name => "ReleaseDecade";
        public RestrictionValueType RestrictionValueType => RestrictionValueType.Range;
        public RestrictionFamily Family => RestrictionFamily.Time;
        public bool IsDateRelated => true;
    }

    public class ValueProvider : RestrictionRangeValueProvider<Definition>
    {
        public override IComparable GetValue(AnimeInfo animeInfo)
        {
            return (animeInfo.Year / 10) * 10;
        }
    }
}
