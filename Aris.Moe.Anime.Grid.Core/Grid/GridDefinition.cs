namespace Aris.Moe.Anime.Grid.Core.Grid;

/// <summary>
/// Defines a grid for an Anime Grid puzzle
/// </summary>
public class GridDefinition
{
    public int Id { get; }
    public IAnimeRestriction[] Columns { get; }
    public IAnimeRestriction[] Rows { get; }

    public GridDefinition(int id, params (IAnimeRestriction Column, IAnimeRestriction Row)[] restrictionPairs)
    {
        Id = id;
        Columns = restrictionPairs.Select(p => p.Column).ToArray();
        Rows = restrictionPairs.Select(p => p.Row).ToArray();
    }
}