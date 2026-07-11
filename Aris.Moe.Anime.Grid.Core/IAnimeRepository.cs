using Aris.Moe.Anime.Grid.Core.Anime;

namespace Aris.Moe.Anime.Grid.Core;

public interface IAnimeRepository
{
    Task<AnimeInfo[]> GetAll();
    Task InsertOrUpdate(AnimeInfo[] anime);
}