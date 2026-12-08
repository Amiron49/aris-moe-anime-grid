namespace Aris.Moe.Anime.Grid.Dtos;

/// <summary>
/// The current player's stats. Only finished grids of daily puzzles count; archive plays count too.
/// </summary>
public record PlayerStatsDto(
    int Played,
    int Finished,
    double CompletionRate,
    double AverageScore,
    int BestScore,
    double AverageGuesses,
    int CurrentStreak,
    int BestStreak,
    TierCountsDto TierCounts);

/// <summary>
/// How many correct answers of each rarity tier, over all finished grids.
/// </summary>
public record TierCountsDto(int Common, int Uncommon, int Rare, int VeryRare);

public enum ArchiveStatus
{
    NotStarted,
    InProgress,
    Finished
}

/// <summary>
/// One past puzzle and how far the current player got.
/// </summary>
public record ArchiveEntryDto(DateOnly Date, ArchiveStatus Status, int? Score, int? MaxScore, bool GaveUp);

public record ArchiveDto(DateOnly From, DateOnly To, ArchiveEntryDto[] Entries);
