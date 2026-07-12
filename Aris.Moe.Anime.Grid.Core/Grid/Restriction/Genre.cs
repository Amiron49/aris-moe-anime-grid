using System.Text.Json.Nodes;
using Aris.Moe.Anime.Grid.Core.Anime;

namespace Aris.Moe.Anime.Grid.Core.Grid.Restriction;

public class Genre(string genre) : IAnimeRestriction<string, Genre.Definition, Genre>
{
    public string Config { get; } = genre;

    public bool Matches(AnimeInfo animeInfo)
    {
        return animeInfo.Genres.Contains(Config, StringComparer.OrdinalIgnoreCase);
    }

    public string Explain() => $"{Config}";

    public static Genre Create(string value)
    {
        return new Genre(value);
    }

    public class Definition : IAnimeRestrictionDefinition<Definition>
    {
        public string Name => "Genre";
    }
}

