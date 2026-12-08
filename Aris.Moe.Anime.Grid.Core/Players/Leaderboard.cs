namespace Aris.Moe.Anime.Grid.Core.Players;

/// <summary>
/// One finished daily grid of a player with a display name.
/// </summary>
public record LeaderboardResult(Guid PlayerId, string DisplayName, DateOnly Date, int Score, int GuessCount, DateTimeOffset FinishedAt);

/// <summary>
/// One line of a leaderboard. Players with the same score and guess count share a rank.
/// </summary>
public record LeaderboardLine(int Rank, Guid PlayerId, string DisplayName, int Score, int GuessCount, int Played);

public interface ILeaderboardRepository
{
    /// <summary>
    /// Finished grids of daily puzzles from <paramref name="first"/> to <paramref name="last"/> (inclusive), only of players
    /// with an account and a display name.
    /// </summary>
    Task<IReadOnlyList<LeaderboardResult>> Results(DateOnly first, DateOnly last);
}

public static class Leaderboard
{
    /// <summary>
    /// Ranks the results by total score, then fewer guesses, then (for a single day) who finished first.
    /// </summary>
    public static IReadOnlyList<LeaderboardLine> Rank(IEnumerable<LeaderboardResult> results)
    {
        var totals = results
            // A player has one grid per puzzle; should there ever be two, the better one counts.
            .GroupBy(r => (r.PlayerId, r.Date))
            .Select(g => g.OrderByDescending(r => r.Score).ThenBy(r => r.GuessCount).First())
            .GroupBy(r => r.PlayerId)
            .Select(g => new
            {
                PlayerId = g.Key,
                g.First().DisplayName,
                Score = g.Sum(r => r.Score),
                Guesses = g.Sum(r => r.GuessCount),
                Played = g.Count(),
                FirstFinished = g.Max(r => r.FinishedAt)
            })
            .OrderByDescending(t => t.Score)
            .ThenBy(t => t.Guesses)
            .ThenBy(t => t.FirstFinished)
            .ToList();

        var lines = new List<LeaderboardLine>(totals.Count);
        for (var i = 0; i < totals.Count; i++)
        {
            var t = totals[i];
            var tied = i > 0 && totals[i - 1].Score == t.Score && totals[i - 1].Guesses == t.Guesses;
            var rank = tied ? lines[i - 1].Rank : i + 1;
            lines.Add(new LeaderboardLine(rank, t.PlayerId, t.DisplayName, t.Score, t.Guesses, t.Played));
        }

        return lines;
    }
}
