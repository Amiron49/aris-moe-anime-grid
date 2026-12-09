using Aris.Moe.Anime.Grid.Core.Anime;

namespace Aris.Moe.Anime.Grid.Core.Grid.Restriction;

/// <summary>
/// Matches anime among the N most popular on AniList. Uses <see cref="AnimeInfo.PopularityRank"/>, which is only set
/// while the AniList popularity list is loaded.
/// </summary>
public class Popular(int rank) : IAnimeRestriction<int, Popular.Definition, Popular>
{
    public int Config { get; } = rank;

    public bool Matches(AnimeInfo animeInfo) => animeInfo.PopularityRank <= Config;

    public string Explain() => $"Top {Config} most popular";

    public string Describe() => $"Among the {Config} most popular anime on AniList, based on this week's ranking.";

    public static Popular Create(int value) => new(value);

    public class Definition : IAnimeRestrictionDefinition<Definition>
    {
        public string Name => "Popular";
        public RestrictionValueType RestrictionValueType => RestrictionValueType.Range;
        public RestrictionFamily Family => RestrictionFamily.Popularity;
    }

    public class ValueProvider : RestrictionRangeValueProvider<Definition>
    {
        public override IComparable GetValue(AnimeInfo animeInfo)
        {
            return animeInfo.PopularityRank ?? int.MaxValue;
        }
    }
}
