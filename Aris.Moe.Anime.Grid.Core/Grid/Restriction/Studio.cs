using Aris.Moe.Anime.Grid.Core.Anime;

namespace Aris.Moe.Anime.Grid.Core.Grid.Restriction;

public class Studio(int studioId) : IAnimeRestriction<int, Studio.Definition, Studio>
{
    public int Config { get; } = studioId;

    public bool Matches(AnimeInfo animeInfo) => animeInfo.MainStudio == Config;

    public string Explain() => $"Studio ID: {Config}";

    public static Studio Create(int value) => new(value);

    public class Definition : IAnimeRestrictionDefinition<Definition>
    {
        public string Name => "Studio";
    }
}
