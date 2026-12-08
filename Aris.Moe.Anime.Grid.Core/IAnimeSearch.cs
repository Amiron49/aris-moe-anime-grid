using Aris.Moe.Anime.Grid.Core.Anime;
using Aris.Moe.Anime.Grid.Core.Grid;

namespace Aris.Moe.Anime.Grid.Core;

public interface IAnimeSearch
{
    /// <summary>
    /// Finds anime by partial name and fuzzy match in either title or synonyms. Best matches first.
    /// Queries shorter than 2 characters return nothing.
    /// </summary>
    /// <param name="input">What the player typed.</param>
    /// <param name="max">Maximum number of results.</param>
    Task<AnimeInfo[]> Find(string input, int max = 10);

    /// <summary>
    /// How many anime match all given restrictions.
    /// </summary>
    Task<int> PossibleMatches(IAnimeRestriction restriction, params IAnimeRestriction[] restrictions);

    /// <summary>
    /// All anime matching all given restrictions, best-known first.
    /// </summary>
    Task<AnimeInfo[]> Matches(IAnimeRestriction restriction, params IAnimeRestriction[] restrictions);
}
