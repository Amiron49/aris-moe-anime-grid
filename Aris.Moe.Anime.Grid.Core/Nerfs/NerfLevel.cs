namespace Aris.Moe.Anime.Grid.Core.Nerfs;

/// <summary>
/// The choices of a nerf vote, from weakest to strongest. The order matters: the result of a vote is the median.
/// </summary>
public enum NerfLevel
{
    /// <summary>
    /// Leave the clue as it is (an existing nerf stays).
    /// </summary>
    ChangeNothing = 0,
    Less10 = 1,
    Less25 = 2,
    Less50 = 3,
    Less75 = 4,

    /// <summary>
    /// Never generate the clue.
    /// </summary>
    Ban = 5
}

public static class NerfLevels
{
    /// <summary>
    /// The chance that the clue is taken out of the candidates before a grid is generated: 0 to 1.
    /// </summary>
    public static double DropChance(this NerfLevel level) => level switch
    {
        NerfLevel.Less10 => 0.10,
        NerfLevel.Less25 => 0.25,
        NerfLevel.Less50 => 0.50,
        NerfLevel.Less75 => 0.75,
        NerfLevel.Ban => 1,
        _ => 0
    };

    /// <summary>
    /// The result of a vote: the median vote, the lower one on an even split, so at least half of the voters wanted this
    /// much or more, and at least half this much or less. The choices are ordered, so unlike "most votes wins" similar
    /// choices don't split the vote. No votes means <see cref="NerfLevel.ChangeNothing"/>.
    /// </summary>
    public static NerfLevel Median(IReadOnlyDictionary<NerfLevel, int> counts)
    {
        var total = counts.Values.Where(c => c > 0).Sum();
        if (total == 0)
            return NerfLevel.ChangeNothing;

        // The lower median is vote number ceil(total / 2) in ascending order.
        var target = (total + 1) / 2;
        var seen = 0;
        foreach (var level in Enum.GetValues<NerfLevel>().Order())
        {
            seen += Math.Max(0, counts.GetValueOrDefault(level));
            if (seen >= target)
                return level;
        }

        return NerfLevel.ChangeNothing;
    }
}
