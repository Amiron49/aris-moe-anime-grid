namespace Aris.Moe.Anime.Grid.Core.Grid;

public interface IGridRepository
{
    Task Save(GridDefinition grid);
    Task<GridDefinition?> Get(Guid id);
    Task<GridDefinition?> GetByDate(DateOnly date);
}
