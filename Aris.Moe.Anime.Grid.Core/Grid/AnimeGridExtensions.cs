namespace Aris.Moe.Anime.Grid.Core.Grid;

public static class AnimeGridExtensions
{
    extension(GridDefinition grid)
    {
        public int Slots => (int) Math.Pow(grid.Columns.Length, 2);

        public (IAnimeRestriction Column, IAnimeRestriction Row)? GetByIndex(uint index)
        {
            if (index > grid.Slots - 1)
                return null;

            var row = index / grid.Columns.Length;
            var col = index % grid.Columns.Length;
            return (grid.Columns[col], grid.Rows[row]);
        }
    }
}