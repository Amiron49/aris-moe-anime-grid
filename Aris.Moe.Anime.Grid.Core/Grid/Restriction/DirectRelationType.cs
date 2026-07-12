using Aris.Moe.Anime.Grid.Core.Anime;

namespace Aris.Moe.Anime.Grid.Core.Grid.Restriction;

public class DirectRelationType(Source source) : IAnimeRestriction<Source, DirectRelationType.Definition, DirectRelationType>
{
    public Source Config { get; } = source;

    public bool Matches(AnimeInfo animeInfo) => animeInfo.Source == Config;

    public string Explain() => Config switch {
        Source.Other => throw new NotSupportedException(),
        Source.Original => "Original",
        Source.Manga => "Based on Manga",
        Source.VisualNovel => "Based on Visual Novel",
        _ => throw new ArgumentOutOfRangeException()
    };

    public static DirectRelationType Create(Source value) => new(value);

    public class Definition : IAnimeRestrictionDefinition<Definition>
    {
        public string Name => "DirectRelationType";
    }
}
