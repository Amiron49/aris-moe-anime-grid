using Aris.Moe.Anime.Grid.Core.Nerfs;

namespace Aris.Moe.Anime.Grid.Core.Tests;

public class NerfLevelTests
{
    private static Dictionary<NerfLevel, int> Votes(params (NerfLevel Level, int Count)[] votes) =>
        votes.ToDictionary(v => v.Level, v => v.Count);

    [Test]
    public async Task Median_NoVotes_ChangesNothing() =>
        await Assert.That(NerfLevels.Median(Votes())).IsEqualTo(NerfLevel.ChangeNothing);

    [Test]
    public async Task Median_SimilarChoicesDontSplitTheVote()
    {
        // Plurality would pick "change nothing", although 60% want at least a 75% nerf.
        var result = NerfLevels.Median(Votes((NerfLevel.ChangeNothing, 40), (NerfLevel.Less75, 30), (NerfLevel.Ban, 30)));
        await Assert.That(result).IsEqualTo(NerfLevel.Less75);
    }

    [Test]
    public async Task Median_EvenSplit_TakesTheLowerMiddle()
    {
        var result = NerfLevels.Median(Votes((NerfLevel.ChangeNothing, 1), (NerfLevel.Ban, 1)));
        await Assert.That(result).IsEqualTo(NerfLevel.ChangeNothing);
    }

    [Test]
    public async Task Median_SingleVote_Wins() =>
        await Assert.That(NerfLevels.Median(Votes((NerfLevel.Less25, 1)))).IsEqualTo(NerfLevel.Less25);

    [Test]
    [Arguments(NerfLevel.ChangeNothing, 0)]
    [Arguments(NerfLevel.Less10, 0.10)]
    [Arguments(NerfLevel.Less25, 0.25)]
    [Arguments(NerfLevel.Less50, 0.50)]
    [Arguments(NerfLevel.Less75, 0.75)]
    [Arguments(NerfLevel.Ban, 1)]
    public async Task DropChance_MatchesTheChoice(NerfLevel level, double chance) =>
        await Assert.That(level.DropChance()).IsEqualTo(chance);
}
