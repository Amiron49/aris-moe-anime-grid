using Aris.Moe.Anime.Grid.Core.Anime;

namespace Aris.Moe.Anime.Grid.Core.Grid.Restriction;

/// <summary>
/// Not among the N most popular anime on AniList. Only matches while a popularity list is loaded, otherwise every
/// anime would count as "outside".
/// </summary>
public class Unpopular(int rank) : IAnimeRestriction<int, Unpopular.Definition, Unpopular>
{
    public int Config { get; } = rank;

    public bool Matches(AnimeInfo animeInfo) =>
        animeInfo.PopularityKnown && (animeInfo.PopularityRank == null || animeInfo.PopularityRank > Config);

    public string Explain() => $"Outside the top {Config} most popular";

    public string Describe() => $"Not among the {Config} most popular anime on AniList, based on this week's ranking.";

    public static Unpopular Create(int value) => new(value);

    public class Definition : IAnimeRestrictionDefinition<Definition>
    {
        public string Name => "Unpopular";
        public RestrictionValueType RestrictionValueType => RestrictionValueType.Range;
        public RestrictionFamily Family => RestrictionFamily.Popularity;
    }

    public class ValueProvider : RestrictionRangeValueProvider<Definition>
    {
        public override IComparable GetValue(AnimeInfo animeInfo) => animeInfo.PopularityRank ?? int.MaxValue;
    }
}
