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
    /// Why the anime is left out of grids on <paramref name="today"/>, or null when it is playable.
    /// </summary>
    public static string? WhyNotPlayable(AnimeInfo anime, DateOnly today) => anime.Status switch
    {
        AiringStatus.Upcoming => "Hasn't aired yet.",
        AiringStatus.Ongoing when IsFresh(anime, today) =>
            "Still airing and started this season or last, so it's too new to be an answer.",
        _ => null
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

    /// <summary>
    /// Sets <see cref="AnimeInfo.Top"/>: rank by score among the <paramref name="ranked"/> anime that have a score, and
    /// null for everything else in <paramref name="all"/>. Only playable anime are ranked, so unaired shows with hype
    /// scores from a handful of votes don't take the top ranks. Ties are broken by ID so ranks are stable between loads.
    /// </summary>
    public static void AssignRatingRanks(IEnumerable<AnimeInfo> all, IEnumerable<AnimeInfo> ranked)
    {
        foreach (var anime in all)
            anime.Top = null;

        var ordered = ranked
            .Where(a => a.Score != null)
            .OrderByDescending(a => a.Score)
            .ThenBy(a => a.Id)
            .ToList();

        for (var i = 0; i < ordered.Count; i++)
            ordered[i].Top = i + 1;
    }
}
