using Aris.Moe.Anime.Grid.Core.Anime;
using Aris.Moe.Anime.Grid.Core.Grid;

namespace Aris.Moe.Anime.Grid.Core;

public interface IAnimeSearch
{
    /// <summary>
    /// Finds anime by partial name and fuzzy match in either title or synonyms
    /// </summary>
    /// <param name="input"></param>
    /// <param name="max">Maximum Number of results</param>
    /// <returns>List</returns>
    public AnimeInfo[] Find(string input, int max = 10);

    public int PossibleMatches(IAnimeRestriction restriction, params IAnimeRestriction[] restrictions);
}