namespace Aris.Moe.Anime.Grid.Core.Grid;

public interface IAnimeGridRepository
{
    Task Insert(Guid ownerId, AnimeGrid grid);
    Task Update(AnimeGrid grid);
    Task<AnimeGrid?> Get(Guid id);
    Task<IEnumerable<AnimeGrid>> Get(Guid ownerId, Guid gridDefinitionId);
}
