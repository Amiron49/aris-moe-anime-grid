using Aris.Moe.Anime.Grid.Core.Daily;
using Aris.Moe.Anime.Grid.Core.Grid;
using Aris.Moe.Anime.Grid.Core.Players;
using Aris.Moe.Anime.Grid.Core.Scoring;
using Aris.Moe.Anime.Grid.Dtos;
using Aris.Moe.Anime.Grid.Services;
using Microsoft.AspNetCore.Mvc;

namespace Aris.Moe.Anime.Grid.Controllers;

[ApiController]
// Under DailyAnimeGrid so it never collides with the /archive page of the frontend.
[Route("DailyAnimeGrid/Archive")]
[Produces("application/json")]
public class ArchiveController(
    IGridRepository gridRepository,
    IDailyPuzzleService dailyPuzzle,
    IPlayerRepository players,
    PlayerIdentity identity,
    ILaunchCutoff cutoff,
    IPuzzleClock clock,
    IAnimeRarity rarity) : ControllerBase
{
    public const int MaxDays = 366;

    /// <summary>
    /// Past puzzles (newest first) with the current player's status. Defaults to the last 30 days; never shows future
    /// puzzles or puzzles before the launch cutoff.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<ArchiveDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ArchiveDto>> Get(DateOnly? from, DateOnly? to)
    {
        var today = clock.Today;
        var end = to == null || to > today ? today : to.Value;
        var start = from ?? end.AddDays(-29);
        if (start > end)
            return BadRequest(new ErrorDto("'from' must be on or before 'to'."));
        if (end.DayNumber - start.DayNumber >= MaxDays)
            return BadRequest(new ErrorDto($"At most {MaxDays} days at a time."));

        // Today's grid is generated on first use; make sure it is in the list even before anyone opened it.
        if (end == today)
            await dailyPuzzle.GetForDate(today);

        // Grids before the launch cutoff stay in the database but aren't listed.
        var schedule = await gridRepository.GetSchedule(await cutoff.ClampFrom(start), end);
        var mine = identity.CurrentPlayerId is { } id
            ? (await players.GetGrids(id)).Where(g => g.Date != null).GroupBy(g => g.Date!.Value)
                .ToDictionary(g => g.Key, g => g.First())
            : [];

        var entries = schedule
            .OrderByDescending(s => s.Date)
            .Select(s =>
            {
                var maxScore = s.Grid.Slots * rarity.MaxCellScore;
                if (!mine.TryGetValue(s.Date, out var grid))
                    return new ArchiveEntryDto(s.Date, ArchiveStatus.NotStarted, null, maxScore, false);
                return new ArchiveEntryDto(s.Date, grid.IsFinished ? ArchiveStatus.Finished : ArchiveStatus.InProgress,
                    grid.TotalScore, maxScore, grid.GaveUp);
            })
            .ToArray();

        return Ok(new ArchiveDto(start, end, entries));
    }
}
