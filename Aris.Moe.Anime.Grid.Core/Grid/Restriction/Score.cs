using System.Globalization;
using Aris.Moe.Anime.Grid.Core.Anime;

namespace Aris.Moe.Anime.Grid.Core.Grid.Restriction;

public class Score(double min) : IAnimeRestriction<double, Score.Definition, Score>
{
    public double Config { get; } = min;

    public bool Matches(AnimeInfo animeInfo) => animeInfo.Score >= Config;

    public string Explain() => $"Rated {Formatted}+";

    public string Describe() => $"Average rating of {Formatted} or higher across anime databases.";

    private string Formatted => Config.ToString("0.0", CultureInfo.InvariantCulture);

    public static Score Create(double value) => new(value);

    public class Definition : IAnimeRestrictionDefinition<Definition>
    {
        public string Name => "Score";
        public RestrictionValueType RestrictionValueType => RestrictionValueType.Range;
        public RestrictionFamily Family => RestrictionFamily.Rating;
    }

    public class ValueProvider : RestrictionRangeValueProvider<Definition>
    {
        public override IComparable GetValue(AnimeInfo animeInfo)
        {
            return animeInfo.Score ?? -1.0;
        }
    }
}
