using Aris.Moe.Anime.Grid.Core.Players;

namespace Aris.Moe.Anime.Grid.Core.Tests;

public class LeaderboardTests
{
    private static readonly DateOnly Today = new(2026, 12, 8);
    private static readonly Guid A = Guid.NewGuid(), B = Guid.NewGuid(), C = Guid.NewGuid();

    private static LeaderboardResult Result(Guid player, int dayOffset, int score, int guesses, int minute = 0) =>
        new(player, player == A ? "A" : player == B ? "B" : "C", Today.AddDays(dayOffset), score, guesses,
            DateTimeOffset.UnixEpoch.AddMinutes(minute));

    [Test]
    public async Task Rank_ByScoreThenGuessesThenFinishTime()
    {
        var lines = Leaderboard.Rank([
            Result(A, 0, 300, 12, minute: 5),
            Result(B, 0, 300, 10, minute: 9),
            Result(C, 0, 500, 20, minute: 1)
        ]);

        await Assert.That(string.Join(",", lines.Select(l => l.DisplayName))).IsEqualTo("C,B,A");
        await Assert.That(string.Join(",", lines.Select(l => l.Rank))).IsEqualTo("1,2,3");
    }

    [Test]
    public async Task Rank_TiesShareARank()
    {
        var lines = Leaderboard.Rank([
            Result(A, 0, 300, 10, minute: 1),
            Result(B, 0, 300, 10, minute: 2),
            Result(C, 0, 100, 10)
        ]);

        await Assert.That(string.Join(",", lines.Select(l => l.Rank))).IsEqualTo("1,1,3");
    }

    [Test]
    public async Task Rank_SumsDaysAndCountsEachPuzzleOnce()
    {
        var lines = Leaderboard.Rank([
            Result(A, 0, 100, 9),
            Result(A, -1, 200, 9),
            Result(A, -1, 50, 9), // a second grid of the same puzzle: only the better one counts
            Result(B, 0, 250, 9)
        ]);

        var a = lines.Single(l => l.PlayerId == A);
        await Assert.That(a.Score).IsEqualTo(300);
        await Assert.That(a.Played).IsEqualTo(2);
        await Assert.That(a.Rank).IsEqualTo(1);
    }

    private static PlayerGridSummary Grid(bool finished, params int?[] scores) =>
        new(Guid.NewGuid(), Guid.NewGuid(), Today, DateTimeOffset.UnixEpoch, finished, false, 10, scores);

    [Test]
    public async Task Merge_FinishedBeatsUnfinished_ThenHigherScore()
    {
        await Assert.That(MergeRules.Replaces(Grid(true, 10), Grid(false, 90, 90))).IsTrue();
        await Assert.That(MergeRules.Replaces(Grid(false, 90, 90), Grid(true, 10))).IsFalse();
        await Assert.That(MergeRules.Replaces(Grid(true, 80), Grid(true, 50))).IsTrue();
        await Assert.That(MergeRules.Replaces(Grid(true, 50), Grid(true, 50))).IsFalse();
    }
}
