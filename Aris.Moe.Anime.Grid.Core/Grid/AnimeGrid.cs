using Aris.Moe.Anime.Grid.Core.Anime;
using FluentResults;

namespace Aris.Moe.Anime.Grid.Core.Grid;

public class AnimeGrid(Guid id, GridDefinition gridDefinition, AnimeInfo?[] existingEntries)
{
    /// <summary>
    /// Attempts to set the anime at the given index. Will fail if the anime is already in the grid or if the anime does not fulfill the grid's restrictions.
    /// </summary>
    /// <param name="index"></param>
    /// <param name="animeInfo"></param>
    /// <returns></returns>
    public Result TrySet(int index, AnimeInfo animeInfo)
    {
        throw new NotImplementedException();
    }

    public int Grade()
    {
        throw new NotImplementedException();
    }
}