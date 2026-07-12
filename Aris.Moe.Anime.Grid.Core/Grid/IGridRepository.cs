namespace Aris.Moe.Anime.Grid.Core.Grid;

public interface IGridRepository
{
    Task Save(GridDefinition grid, DateOnly date);
    Task<GridDefinition?> Get(DateOnly date);
    Task<GridDefinition?> Get(int id);
}
