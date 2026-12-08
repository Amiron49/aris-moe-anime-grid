using Aris.Moe.Anime.Grid.Core.Anime;

namespace Aris.Moe.Anime.Grid.Core.Popularity;

/// <summary>
/// Popularity rank of an anime among the most popular anime (for example the AniList top 500).
/// </summary>
/// <param name="Rank">1 = most popular.</param>
/// <param name="Popularity">Number of users that have the anime on their list.</param>
public record PopularityEntry(int Rank, int Popularity);

/// <summary>
/// Provides popularity information for the most popular anime. Anime outside the tracked top list have no entry.
/// </summary>
public interface IAnimePopularity
{
    /// <summary>
    /// Whether a popularity list is currently loaded. When false, <see cref="Get"/> always returns null.
    /// </summary>
    bool IsLoaded { get; }

    /// <summary>
    /// When the currently loaded list was fetched, or null if nothing is loaded.
    /// </summary>
    DateTimeOffset? FetchedAt { get; }

    /// <summary>
    /// Number of anime in the loaded list.
    /// </summary>
    int Count { get; }

    /// <summary>
    /// Popularity count of the least popular anime in the loaded list (for example #500), or null if nothing is loaded.
    /// </summary>
    int? LowestPopularity { get; }

    /// <summary>
    /// Returns the popularity entry of the given anime, matched by its MyAnimeList ID first and its AniList ID second.
    /// Returns null if the anime isn't in the tracked list or nothing is loaded.
    /// </summary>
    PopularityEntry? Get(AnimeInfo anime);

    /// <summary>
    /// Shortcut for <c>Get(anime)?.Rank</c>.
    /// </summary>
    int? Rank(AnimeInfo anime) => Get(anime)?.Rank;

    /// <summary>
    /// Raised after a new list has been loaded.
    /// </summary>
    event Action? Changed;
}
