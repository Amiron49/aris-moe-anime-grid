using Aris.Moe.Anime.Grid.Core.Anime;

namespace Aris.Moe.Anime.Grid.Core.Grid.Restriction;

/// <summary>
/// Produced (financed or published) by a company, such as Aniplex or Kadokawa. Not the animation studio.
/// </summary>
public class Producer(string producer) : IAnimeRestriction<string, Producer.Definition, Producer>
{
    public string Config { get; } = producer;

    public bool Matches(AnimeInfo animeInfo) => animeInfo.Producers.Contains(Config, StringComparer.OrdinalIgnoreCase);

    public string Explain() => $"Producer: {Labels.TitleCase(Config)}";

    public string Describe() => $"{Labels.TitleCase(Config)} is listed as a producer (not necessarily the animation studio).";

    public static Producer Create(string value) => new(value);

    public class Definition : IAnimeRestrictionDefinition<Definition>
    {
        public string Name => "Producer";
        public RestrictionValueType RestrictionValueType => RestrictionValueType.Specific;
        public RestrictionFamily Family => RestrictionFamily.Producer;
    }

    public class ValueProvider : RestrictionSpecificValueProvider<Definition>
    {
        public override IEnumerable<object> GetValue(AnimeInfo animeInfo)
        {
            return animeInfo.Producers;
        }
    }
}
