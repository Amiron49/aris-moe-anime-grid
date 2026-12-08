using Aris.Moe.Anime.Grid.Core.Scoring;

namespace Aris.Moe.Anime.Grid.Core.Players;

public record PlayerStats(
    int Played,
    int Finished,
    double CompletionRate,
    double AverageScore,
    int BestScore,
    double AverageGuesses,
    int CurrentStreak,
    int BestStreak,
    IReadOnlyDictionary<RarityTier, int> TierCounts)
{
    public static PlayerStats Calculate(IEnumerable<PlayerGridSummary> grids, DateOnly today, Func<int, RarityTier> tier)
    {
        var daily = grids.Where(g => g.Date != null && g.Date <= today).ToList();
        var finished = daily.Where(g => g.IsFinished).ToList();

        var tierCounts = Enum.GetValues<RarityTier>().ToDictionary(t => t, _ => 0);
        foreach (var score in finished.SelectMany(g => g.CellScores).OfType<int>())
            tierCounts[tier(score)]++;

        var (current, best) = Streaks(finished.Select(g => g.Date!.Value), today);

        return new PlayerStats(
            daily.Count,
            finished.Count,
            daily.Count == 0 ? 0 : Math.Round((double)finished.Count / daily.Count, 3),
            finished.Count == 0 ? 0 : Math.Round(finished.Average(g => g.TotalScore), 1),
            finished.Count == 0 ? 0 : finished.Max(g => g.TotalScore),
            finished.Count == 0 ? 0 : Math.Round(finished.Average(g => g.GuessCount), 1),
            current,
            best,
            tierCounts);
    }

    /// <summary>
    /// A streak is a run of consecutive puzzle dates with a finished grid. Archive plays count, so finishing an
    /// old puzzle can close a gap. The current streak counts back from today, or from yesterday while today's
    /// grid isn't finished yet.
    /// </summary>
    public static (int Current, int Best) Streaks(IEnumerable<DateOnly> finishedDates, DateOnly today)
    {
        var dates = finishedDates.Where(d => d <= today).ToHashSet();
        if (dates.Count == 0)
            return (0, 0);

        var best = 0;
        foreach (var date in dates)
        {
            // Only start counting at the first day of a run.
            if (dates.Contains(date.AddDays(-1)))
                continue;
            var length = 1;
            while (dates.Contains(date.AddDays(length)))
                length++;
            best = Math.Max(best, length);
        }

        var day = dates.Contains(today) ? today : today.AddDays(-1);
        var current = 0;
        while (dates.Contains(day))
        {
            current++;
            day = day.AddDays(-1);
        }

        return (current, best);
    }
}
