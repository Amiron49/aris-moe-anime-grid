using Aris.Moe.Anime.Grid.Core.Anime;

namespace Aris.Moe.Anime.Grid.Core.Grid.Restriction;

public class Popularity(int minPopularity) : IAnimeRestriction<int, Popularity.Definition, Popularity>
{
    public int Config { get; } = minPopularity;

    public bool Matches(AnimeInfo animeInfo) => animeInfo.Popularity >= Config;

    public string Explain() => $"Top {Config} Anilist";

    public static Popularity Create(int value) => new(value);

    public class Definition : IAnimeRestrictionDefinition<Definition>
    {
        public string Name => "Popularity";
    }
}
