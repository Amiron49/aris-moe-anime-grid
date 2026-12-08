using Aris.Moe.Anime.Grid.Core.Players;
using Aris.Moe.Anime.Grid.Core.Scoring;

namespace Aris.Moe.Anime.Grid.Core.Tests;

public class PlayerStatsTests
{
    private static readonly DateOnly Today = new(2026, 12, 8);

    private static DateOnly Day(int offset) => Today.AddDays(offset);

    private static PlayerGridSummary Grid(DateOnly? date, bool finished, params int?[] scores) =>
        new(Guid.NewGuid(), Guid.NewGuid(), date, DateTimeOffset.UnixEpoch, finished, false, 10, scores);

    private static RarityTier Tier(int score) => score switch
    {
        < 40 => RarityTier.Common,
        < 65 => RarityTier.Uncommon,
        < 85 => RarityTier.Rare,
        _ => RarityTier.VeryRare
    };

    [Test]
    public async Task Streaks_CountBackFromToday()
    {
        var (current, best) = PlayerStats.Streaks([Day(0), Day(-1), Day(-2), Day(-5), Day(-6)], Today);
        await Assert.That(current).IsEqualTo(3);
        await Assert.That(best).IsEqualTo(3);
    }

    [Test]
    public async Task Streaks_TodayNotYetPlayed_CountsFromYesterday()
    {
        var (current, _) = PlayerStats.Streaks([Day(-1), Day(-2)], Today);
        await Assert.That(current).IsEqualTo(2);
    }

    [Test]
    public async Task Streaks_AGapEndsTheCurrentStreak_ButKeepsTheBest()
    {
        var (current, best) = PlayerStats.Streaks([Day(-2), Day(-3), Day(-4), Day(-5)], Today);
        await Assert.That(current).IsEqualTo(0);
        await Assert.That(best).IsEqualTo(4);
    }

    [Test]
    public async Task Streaks_ArchivePlayFillsAGap()
    {
        DateOnly[] before = [Day(0), Day(-1), Day(-3), Day(-4)];
        await Assert.That(PlayerStats.Streaks(before, Today).Current).IsEqualTo(2);

        // Finishing the puzzle of 2 days ago later, from the archive, joins the two runs.
        var after = PlayerStats.Streaks([.. before, Day(-2)], Today);
        await Assert.That(after.Current).IsEqualTo(5);
        await Assert.That(after.Best).IsEqualTo(5);
    }

    [Test]
    public async Task Streaks_IgnoreFutureDates()
    {
        var (current, best) = PlayerStats.Streaks([Day(1), Day(2)], Today);
        await Assert.That(current).IsEqualTo(0);
        await Assert.That(best).IsEqualTo(0);
    }

    [Test]
    public async Task Calculate_OnlyFinishedDailyGridsCountForScores()
    {
        PlayerGridSummary[] grids =
        [
            Grid(Day(0), true, 10, 50, 90, null),
            Grid(Day(-1), true, 70, 70, 70, 70),
            Grid(Day(-2), false, 99, 99, 99, 99), // not finished
            Grid(null, true, 99, 99, 99, 99) // not a daily puzzle
        ];

        var stats = PlayerStats.Calculate(grids, Today, Tier);

        await Assert.That(stats.Played).IsEqualTo(3);
        await Assert.That(stats.Finished).IsEqualTo(2);
        await Assert.That(stats.CompletionRate).IsEqualTo(0.667);
        await Assert.That(stats.AverageScore).IsEqualTo(215.0);
        await Assert.That(stats.BestScore).IsEqualTo(280);
        await Assert.That(stats.AverageGuesses).IsEqualTo(10.0);
        await Assert.That(stats.CurrentStreak).IsEqualTo(2);
        await Assert.That(stats.TierCounts[RarityTier.Common]).IsEqualTo(1);
        await Assert.That(stats.TierCounts[RarityTier.Uncommon]).IsEqualTo(1);
        await Assert.That(stats.TierCounts[RarityTier.Rare]).IsEqualTo(4);
        await Assert.That(stats.TierCounts[RarityTier.VeryRare]).IsEqualTo(1);
    }

    [Test]
    public async Task Calculate_NoGrids_IsAllZeros()
    {
        var stats = PlayerStats.Calculate([], Today, Tier);
        await Assert.That(stats.Played).IsEqualTo(0);
        await Assert.That(stats.AverageScore).IsEqualTo(0.0);
        await Assert.That(stats.TierCounts.Values.Sum()).IsEqualTo(0);
    }
}
