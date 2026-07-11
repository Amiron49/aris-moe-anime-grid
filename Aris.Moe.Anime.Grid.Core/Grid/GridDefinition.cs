namespace Aris.Moe.Anime.Grid.Core.Grid;

public class GridDefinition
{
    public int Id { get; }
    public IAnimeRestriction[] Columns { get; }
    public IAnimeRestriction[] Rows { get; }

    public GridDefinition(int id, params (IAnimeRestriction Collumn, IAnimeRestriction Row)[] restrictionPairs)
    {
        Id = id;
        Columns = restrictionPairs.Select(p => p.Collumn).ToArray();
        Rows = restrictionPairs.Select(p => p.Row).ToArray();
    }
}