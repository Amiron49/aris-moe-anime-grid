using Aris.Moe.Anime.Grid.Core.Anime;

namespace Aris.Moe.Anime.Grid.Core.Popularity;

/// <summary>
/// Looks up the popularity of a single anime that isn't in the tracked top list.
/// </summary>
public interface IAnimePopularityLookup
{
    /// <summary>
    /// The number of users that have the anime on their list, or null if it's unknown or the source is unavailable
    /// (for example rate-limited). Callers fall back to a local estimate on null.
    /// </summary>
    Task<int?> LookupPopularity(AnimeInfo anime, CancellationToken ct = default);
}
