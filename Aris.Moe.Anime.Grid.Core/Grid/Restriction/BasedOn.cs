using Aris.Moe.Anime.Grid.Core.Anime;

namespace Aris.Moe.Anime.Grid.Core.Grid.Restriction;

public class BasedOn(SourceMaterial source) : IAnimeRestriction<SourceMaterial, BasedOn.Definition, BasedOn>
{
    public SourceMaterial Config { get; } = source;

    public bool Matches(AnimeInfo animeInfo)
    {
        var tagToSearch = Config switch
        {
            SourceMaterial.Original => "original work",
            SourceMaterial.Manga => "based on a manga",
            SourceMaterial.LightNovel => "based on a light novel",
            _ => throw new ArgumentOutOfRangeException()
        };

        return animeInfo.Tags.Any(t => t.Equals(tagToSearch, StringComparison.OrdinalIgnoreCase));
    }

    public string Explain() => Config switch
    {
        SourceMaterial.Original => "Original Work",
        SourceMaterial.Manga => "Based on a Manga",
        SourceMaterial.LightNovel => "Based on a Light Novel",
        _ => throw new ArgumentOutOfRangeException()
    };

    public static BasedOn Create(SourceMaterial value) => new(value);

    public class Definition : IAnimeRestrictionDefinition<Definition>
    {
        public string Name => "BasedOn";
        public RestrictionValueType RestrictionValueType => RestrictionValueType.Specific;
    }
    
    public class ValueProvider : RestrictionSpecificValueProvider<Definition>
    {
        public override IEnumerable<object> GetValue(AnimeInfo animeInfo)
        {
            if (animeInfo.Tags.Any(t => t.Equals("original work", StringComparison.OrdinalIgnoreCase)))
                yield return SourceMaterial.Original;
            
            if (animeInfo.Tags.Any(t => t.Equals("based on a manga", StringComparison.OrdinalIgnoreCase)))
                yield return SourceMaterial.Manga;
            
            if (animeInfo.Tags.Any(t => t.Equals("based on a light novel", StringComparison.OrdinalIgnoreCase)))
                yield return SourceMaterial.LightNovel;
        }
    }
}
