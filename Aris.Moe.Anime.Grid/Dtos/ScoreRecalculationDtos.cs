namespace Aris.Moe.Anime.Grid.Dtos;

public enum ScoreRecalculationState
{
    Idle,
    Running,
    Finished,
    Failed
}

/// <summary>
/// Progress of the admin score recalculation.
/// </summary>
/// <param name="AnimeTotal">Distinct anime used in any grid.</param>
/// <param name="AnimeDone">Distinct anime handled so far, skipped ones included.</param>
/// <param name="AnimeSkipped">Anime left unchanged: missing from the data, or AniList couldn't answer for them.</param>
/// <param name="EntriesChanged">Filled cells whose stored score changed.</param>
/// <param name="Error">Why the last run failed.</param>
public record ScoreRecalculationStatusDto(
    ScoreRecalculationState State,
    DateTimeOffset? StartedAt,
    DateTimeOffset? FinishedAt,
    int AnimeTotal,
    int AnimeDone,
    int AnimeSkipped,
    int EntriesChanged,
    string? Error);
