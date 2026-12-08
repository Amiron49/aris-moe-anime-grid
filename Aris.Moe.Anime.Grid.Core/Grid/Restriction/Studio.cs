using Aris.Moe.Anime.Grid.Core.Anime;

namespace Aris.Moe.Anime.Grid.Core.Grid.Restriction;

public class Studio(string studio) : IAnimeRestriction<string, Studio.Definition, Studio>
{
    public string Config { get; } = studio;

    public bool Matches(AnimeInfo animeInfo) => animeInfo.Studios.Contains(Config, StringComparer.OrdinalIgnoreCase);

    public string Explain() => $"Studio: {Labels.TitleCase(Config)}";

    public string Describe() => $"Animated by {Labels.TitleCase(Config)}.";

    public static Studio Create(string value) => new(value);

    public class Definition : IAnimeRestrictionDefinition<Definition>
    {
        public string Name => "Studio";
        public RestrictionValueType RestrictionValueType => RestrictionValueType.Specific;
        public RestrictionFamily Family => RestrictionFamily.Studio;
    }

    public class ValueProvider : RestrictionSpecificValueProvider<Definition>
    {
        public override IEnumerable<object> GetValue(AnimeInfo animeInfo)
        {
            return animeInfo.Studios;
        }
    }
}
