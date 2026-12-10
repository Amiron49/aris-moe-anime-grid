using Aris.Moe.Anime.Grid.Core;
using Aris.Moe.Anime.Grid.Core.Scoring;
using Aris.Moe.Anime.Grid.DataAccess;
using Aris.Moe.Anime.Grid.DataAccess.AniList;
using Aris.Moe.Anime.Grid.Dtos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.Services;

/// <summary>
/// Recalculates every stored cell score with the current scoring formula and popularity data. Started by an admin, runs
/// in the background, one at a time.
/// <para>
/// Works per distinct anime, in batches of <see cref="ScoringOptions.RecalculationBatchSize"/>: the batch's scores are
/// worked out first (with AniList lookups where needed), then written with one UPDATE per anime in a short transaction.
/// No grids or entries are loaded into memory, and the database is never locked while waiting on AniList.
/// </para>
/// <para>
/// Anime that disappeared from the data keep their stored score (they show as the placeholder worth 0 anyway). When
/// AniList is enabled but couldn't answer for an anime, its score is left alone rather than replaced by the local
/// estimate; those are counted as skipped and a later run picks them up.
/// </para>
/// </summary>
public class ScoreRecalculationService(
    IServiceScopeFactory scopes,
    IAnimeRepository animeRepository,
    IAnimeRarity rarity,
    IOptionsMonitor<ScoringOptions> scoring,
    IOptionsMonitor<AniListOptions> aniList,
    TimeProvider time,
    IHostApplicationLifetime lifetime,
    ILogger<ScoreRecalculationService> logger)
{
    private readonly Lock _lock = new();
    private ScoreRecalculationStatusDto _status = new(ScoreRecalculationState.Idle, null, null, 0, 0, 0, 0, null);

    /// <summary>
    /// The current or last run. Exposed for tests.
    /// </summary>
    public Task Running { get; private set; } = Task.CompletedTask;

    public ScoreRecalculationStatusDto Status
    {
        get { lock (_lock) return _status; }
    }

    /// <summary>
    /// Starts a run unless one is going. Returns false (and the running status) if one already is.
    /// </summary>
    public bool TryStart(out ScoreRecalculationStatusDto status)
    {
        lock (_lock)
        {
            if (_status.State == ScoreRecalculationState.Running)
            {
                status = _status;
                return false;
            }

            _status = new ScoreRecalculationStatusDto(ScoreRecalculationState.Running, time.GetUtcNow(), null, 0, 0, 0, 0, null);
            status = _status;
            Running = Task.Run(() => Run(lifetime.ApplicationStopping));
            return true;
        }
    }

    private void Update(Func<ScoreRecalculationStatusDto, ScoreRecalculationStatusDto> change)
    {
        lock (_lock)
            _status = change(_status);
    }

    private async Task Run(CancellationToken ct)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<GridDbContext>();

            var total = await db.AnimeGridEntries.Select(e => e.AnimeInfoId).Distinct().CountAsync(ct);
            Update(s => s with { AnimeTotal = total });
            logger.LogInformation("Score recalculation started for {Count} distinct anime", total);

            var options = scoring.CurrentValue;
            var batchSize = Math.Max(1, options.RecalculationBatchSize);
            var skipEstimates = aniList.CurrentValue.Enabled;
            var last = int.MinValue;

            while (true)
            {
                var ids = await db.AnimeGridEntries
                    .Where(e => e.AnimeInfoId > last)
                    .Select(e => e.AnimeInfoId)
                    .Distinct()
                    .OrderBy(id => id)
                    .Take(batchSize)
                    .ToListAsync(ct);
                if (ids.Count == 0)
                    break;
                last = ids[^1];

                // Work out the batch's scores before touching the database.
                var scores = new List<(int AnimeId, int Score)>(ids.Count);
                var skipped = 0;
                foreach (var id in ids)
                {
                    var anime = await animeRepository.Get(id);
                    if (anime == null)
                    {
                        skipped++;
                        continue;
                    }

                    var measure = await rarity.Measure(anime, ct);
                    if (measure.Source == RaritySource.Lookup && options.RecalculationLookupDelay > TimeSpan.Zero)
                        await Task.Delay(options.RecalculationLookupDelay, time, ct);

                    if (measure.Source == RaritySource.LocalEstimate && skipEstimates)
                    {
                        skipped++;
                        continue;
                    }

                    scores.Add((id, rarity.ToCellScore(measure.Obscurity)));
                }

                var changed = 0;
                await using (var transaction = await db.Database.BeginTransactionAsync(ct))
                {
                    foreach (var (animeId, score) in scores)
                    {
                        changed += await db.AnimeGridEntries
                            .Where(e => e.AnimeInfoId == animeId && e.CellScore != score)
                            .ExecuteUpdateAsync(set => set.SetProperty(e => e.CellScore, score), ct);
                    }

                    await transaction.CommitAsync(ct);
                }

                Update(s => s with
                {
                    AnimeDone = s.AnimeDone + ids.Count,
                    AnimeSkipped = s.AnimeSkipped + skipped,
                    EntriesChanged = s.EntriesChanged + changed
                });
            }

            Update(s => s with { State = ScoreRecalculationState.Finished, FinishedAt = time.GetUtcNow() });
            var done = Status;
            logger.LogInformation("Score recalculation finished: {Changed} cells changed, {Skipped} anime skipped",
                done.EntriesChanged, done.AnimeSkipped);
        }
        catch (Exception e)
        {
            logger.LogError(e, "Score recalculation failed");
            var message = e is OperationCanceledException ? "Stopped because the server shut down." : e.Message;
            Update(s => s with { State = ScoreRecalculationState.Failed, FinishedAt = time.GetUtcNow(), Error = message });
        }
    }
}
