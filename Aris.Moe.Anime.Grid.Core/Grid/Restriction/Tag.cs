using Aris.Moe.Anime.Grid.Core.Anime;

namespace Aris.Moe.Anime.Grid.Core.Grid.Restriction;

public class Tag(string tag) : IAnimeRestriction<string, Tag.Definition, Tag>
{
    public string Config { get; } = tag;

    public bool Matches(AnimeInfo animeInfo) => animeInfo.Tags.Contains(Config, StringComparer.OrdinalIgnoreCase);

    public string Explain() => $"Tag: {Labels.TitleCase(Config)}";

    public string Describe() => $"Tagged '{Config.ToLowerInvariant()}' on anime databases.";

    public static Tag Create(string value) => new(value);

    public class Definition : IAnimeRestrictionDefinition<Definition>
    {
        public string Name => "Tag";
        public RestrictionValueType RestrictionValueType => RestrictionValueType.Specific;
        public RestrictionFamily Family => RestrictionFamily.Tag;
    }

    public class ValueProvider : RestrictionSpecificValueProvider<Definition>
    {
        public override IEnumerable<object> GetValue(AnimeInfo animeInfo)
        {
            return animeInfo.Tags;
        }
    }
}
