using Aris.Moe.Anime.Grid.Core.Anime;

namespace Aris.Moe.Anime.Grid.Core.Grid.Restriction;

public class Top(int rank) : IAnimeRestriction<int, Top.Definition, Top>
{
    public int Config { get; } = rank;

    public bool Matches(AnimeInfo animeInfo) => animeInfo.Top <= Config;

    public string Explain() => $"Top {Config} rated";

    public string Describe() => $"Among the {Config} highest-rated anime.";

    public static Top Create(int value) => new(value);

    public class Definition : IAnimeRestrictionDefinition<Definition>
    {
        public string Name => "Top";
        public RestrictionValueType RestrictionValueType => RestrictionValueType.Range;
        public RestrictionFamily Family => RestrictionFamily.Rating;
    }

    public class ValueProvider : RestrictionRangeValueProvider<Definition>
    {
        public override IComparable GetValue(AnimeInfo animeInfo)
        {
            return animeInfo.Top ?? int.MaxValue;
        }
    }
}
