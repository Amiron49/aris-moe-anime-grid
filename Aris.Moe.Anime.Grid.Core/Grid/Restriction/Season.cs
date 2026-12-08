using Aris.Moe.Anime.Grid.Core.Anime;

namespace Aris.Moe.Anime.Grid.Core.Grid.Restriction;

/// <summary>
/// Started airing in a season of the year (any year).
/// </summary>
public class Season(AiringSeason season) : IAnimeRestriction<AiringSeason, Season.Definition, Season>
{
    public AiringSeason Config { get; } = season;

    public bool Matches(AnimeInfo animeInfo) => Config != AiringSeason.Unknown && animeInfo.Season == Config;

    public string Explain() => $"{Name} season";

    public string Describe() => $"Started airing in the {Name.ToLowerInvariant()} season ({Months}), in any year.";

    private string Name => Config switch
    {
        AiringSeason.Winter => "Winter",
        AiringSeason.Spring => "Spring",
        AiringSeason.Summer => "Summer",
        AiringSeason.Fall => "Fall",
        _ => throw new NotSupportedException()
    };

    private string Months => Config switch
    {
        AiringSeason.Winter => "January to March",
        AiringSeason.Spring => "April to June",
        AiringSeason.Summer => "July to September",
        AiringSeason.Fall => "October to December",
        _ => throw new NotSupportedException()
    };

    public static Season Create(AiringSeason value) => new(value);

    public class Definition : IAnimeRestrictionDefinition<Definition>
    {
        public string Name => "Season";
        public RestrictionValueType RestrictionValueType => RestrictionValueType.Specific;
        public RestrictionFamily Family => RestrictionFamily.Season;
    }

    public class ValueProvider : RestrictionSpecificValueProvider<Definition>
    {
        public override IEnumerable<object> GetValue(AnimeInfo animeInfo)
        {
            if (animeInfo.Season != AiringSeason.Unknown)
                yield return animeInfo.Season;
        }
    }
}
