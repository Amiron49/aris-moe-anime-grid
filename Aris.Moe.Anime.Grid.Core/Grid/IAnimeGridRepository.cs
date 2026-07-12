namespace Aris.Moe.Anime.Grid.Core.Grid;

public interface IAnimeGridRepository
{
    Task Insert(AnimeGrid grid);
    Task Update(AnimeGrid grid);
    Task<AnimeGrid?> Get(Guid id);
}
