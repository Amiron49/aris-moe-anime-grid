namespace Aris.Moe.Anime.Grid.Core.Anime;

/// <summary>
/// Which anime can be part of a grid: in the generator's pool, in the match counts, in search, and as an accepted answer.
/// Anime that haven't aired yet are never playable. Anime that are still airing are left out while they are fresh
/// (started this season or last), so a show nobody has heard of yet can't be an answer; long-runners like One Piece stay.
/// Left-out anime are still known, so answers placed earlier keep showing.
/// </summary>
public static class PlayablePool
{
    public static bool IsPlayable(AnimeInfo anime, DateOnly today) => anime.Status switch
    {
        AiringStatus.Upcoming => false,
        AiringStatus.Ongoing => !IsFresh(anime, today),
        _ => true
    };

    /// <summary>
    /// Whether the anime started in the season of <paramref name="today"/> or the one before. With an unknown season,
    /// whether it started in the year of the previous season or later.
    /// </summary>
    private static bool IsFresh(AnimeInfo anime, DateOnly today)
    {
        if (anime.Year <= 0)
            return false;

        var previous = SeasonIndex(today) - 1;
        if (anime.Season == AiringSeason.Unknown)
            return anime.Year >= previous / 4;

        return anime.Year * 4 + (int)anime.Season - 1 >= previous;
    }

    /// <summary>
    /// Counts seasons: year * 4, plus 0 for winter (January to March) up to 3 for fall (October to December).
    /// Changes when a new season starts, so a pool cached by this key stays right.
    /// </summary>
    public static int SeasonIndex(DateOnly date) => date.Year * 4 + (date.Month - 1) / 3;
}
