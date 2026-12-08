using Aris.Moe.Anime.Grid.Core.Anime;

namespace Aris.Moe.Anime.Grid.Core.Grid.Restriction;

public class BasedOn(SourceMaterial source) : IAnimeRestriction<SourceMaterial, BasedOn.Definition, BasedOn>
{
    public const string OriginalWorkTag = "original work";
    public const string MangaTag = "based on a manga";
    public const string LightNovelTag = "based on a light novel";

    /// <summary>
    /// Tags that <see cref="BasedOn"/> covers. They are never used as <see cref="Tag"/> restrictions.
    /// </summary>
    public static readonly string[] SourceTags = [OriginalWorkTag, MangaTag, LightNovelTag];

    public SourceMaterial Config { get; } = source;

    public bool Matches(AnimeInfo animeInfo)
    {
        var tagToSearch = Config switch
        {
            SourceMaterial.Original => OriginalWorkTag,
            SourceMaterial.Manga => MangaTag,
            SourceMaterial.LightNovel => LightNovelTag,
            _ => throw new ArgumentOutOfRangeException()
        };

        return animeInfo.Tags.Any(t => t.Equals(tagToSearch, StringComparison.OrdinalIgnoreCase));
    }

    public string Explain() => Config switch
    {
        SourceMaterial.Original => "Original work",
        SourceMaterial.Manga => "Based on a manga",
        SourceMaterial.LightNovel => "Based on a light novel",
        _ => throw new ArgumentOutOfRangeException()
    };

    public string Describe() => Config switch
    {
        SourceMaterial.Original => "Not adapted from an existing work such as a manga or novel.",
        SourceMaterial.Manga => "Adapted from a manga.",
        SourceMaterial.LightNovel => "Adapted from a light novel.",
        _ => throw new ArgumentOutOfRangeException()
    };

    public static BasedOn Create(SourceMaterial value) => new(value);

    public class Definition : IAnimeRestrictionDefinition<Definition>
    {
        public string Name => "BasedOn";
        public RestrictionValueType RestrictionValueType => RestrictionValueType.Specific;
        public RestrictionFamily Family => RestrictionFamily.Source;
    }

    public class ValueProvider : RestrictionSpecificValueProvider<Definition>
    {
        public override IEnumerable<object> GetValue(AnimeInfo animeInfo)
        {
            if (animeInfo.Tags.Any(t => t.Equals(OriginalWorkTag, StringComparison.OrdinalIgnoreCase)))
                yield return SourceMaterial.Original;

            if (animeInfo.Tags.Any(t => t.Equals(MangaTag, StringComparison.OrdinalIgnoreCase)))
                yield return SourceMaterial.Manga;

            if (animeInfo.Tags.Any(t => t.Equals(LightNovelTag, StringComparison.OrdinalIgnoreCase)))
                yield return SourceMaterial.LightNovel;
        }
    }
}
