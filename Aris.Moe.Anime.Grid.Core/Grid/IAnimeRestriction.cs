using Aris.Moe.Anime.Grid.Core.Anime;

namespace Aris.Moe.Anime.Grid.Core.Grid;

public interface IAnimeRestriction
{
    public string Name { get; }
    public bool Matches(AnimeInfo animeInfo);
}