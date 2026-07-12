using Aris.Moe.Anime.Grid.Core.Anime;

namespace Aris.Moe.Anime.Grid.Core.Grid.Restriction;

public class Format(Anime.Format format) : IAnimeRestriction<Anime.Format, Format.Definition, Format>
{
    public Anime.Format Config { get; } = format;

    public bool Matches(AnimeInfo animeInfo) => animeInfo.Format == Config;

    public static Format Create(Anime.Format value) => new(value);

    public class Definition : IAnimeRestrictionDefinition<Definition>
    {
        public string Name => "Format";
    }
}
