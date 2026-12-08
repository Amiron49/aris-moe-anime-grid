namespace Aris.Moe.Anime.Grid.Core.Players;

public static class MergeRules
{
    /// <summary>
    /// Whether <paramref name="candidate"/> should replace <paramref name="existing"/> when two grids of the same puzzle
    /// meet in a merge: a finished grid beats an unfinished one, then the higher score wins, then the existing grid.
    /// </summary>
    public static bool Replaces(PlayerGridSummary candidate, PlayerGridSummary existing)
    {
        if (candidate.IsFinished != existing.IsFinished)
            return candidate.IsFinished;

        return candidate.TotalScore > existing.TotalScore;
    }
}
