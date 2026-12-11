using Aris.Moe.Anime.Grid.Core.Daily;
using Aris.Moe.Anime.Grid.Core.Grid;
using Aris.Moe.Anime.Grid.Dtos;
using Aris.Moe.Anime.Grid.RateLimiting;
using Aris.Moe.Anime.Grid.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.Controllers;

/// <summary>
/// Practice grids: players (guests too) generate their own grids to play outside the daily puzzle. A practice grid is
/// played like a special grid, through its link (/g/{linkId}) and the <c>unlisted</c> parameter of the game endpoints,
/// by anyone who has the link. It has no date, so its plays never count for the archive, stats, streaks or
/// leaderboards, and it is deleted with every play of it once <see cref="TemporaryGridOptions.PracticeLifetime"/> has
/// passed.
/// </summary>
[ApiController]
[Route("[controller]")]
[Produces("application/json")]
public class PracticeController(
    IDailyPuzzleService dailyPuzzle,
    IGridRepository grids,
    IAnimeGridRepository playerGrids,
    PlayerIdentity player,
    DatabaseSize databaseSize,
    IOptionsMonitor<TemporaryGridOptions> options) : ControllerBase
{
    /// <summary>
    /// The player's practice grids that haven't expired yet, newest first, with their progress.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<PracticeOverviewDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PracticeOverviewDto>> List()
    {
        var o = options.CurrentValue;
        var result = new List<PracticeGridDto>();
        if (player.CurrentPlayerId is { } playerId)
            foreach (var practice in await grids.ListTemporary(playerId, TemporaryGridKind.Practice))
                result.Add(await ToDto(playerId, practice));

        return Ok(new PracticeOverviewDto(result.ToArray(), Math.Max(0, o.MaxPracticeGridsPerPlayer),
            (int)Math.Round(o.PracticeLifetime.TotalHours), o.PracticeEnabled));
    }

    /// <summary>
    /// Generates a new practice grid for the player (a guest gets a player cookie, as when playing). 429 when the player
    /// already has as many as they may have at once, 503 when practice is off or the server has no room for more.
    /// </summary>
    [HttpPost]
    [EnableRateLimiting(RateLimits.Practice)]
    [ProducesResponseType<PracticeGridDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status500InternalServerError)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<PracticeGridDto>> Create(CancellationToken ct)
    {
        var o = options.CurrentValue;
        if (!o.PracticeEnabled)
            return Unavailable("Practice grids are turned off right now.");
        if (databaseSize.IsFull ||
            (o.MaxPracticeGrids > 0 && await grids.CountTemporary(TemporaryGridKind.Practice) >= o.MaxPracticeGrids))
            return Unavailable("There's no room for more practice grids right now. Please try again later.");

        var (playerId, _) = await player.GetOrCreatePlayerId();
        if (o.MaxPracticeGridsPerPlayer > 0 &&
            await grids.CountTemporary(TemporaryGridKind.Practice, playerId) >= o.MaxPracticeGridsPerPlayer)
            return StatusCode(StatusCodes.Status429TooManyRequests, new ErrorDto(
                $"You already have {o.MaxPracticeGridsPerPlayer} practice grids. Each one is deleted " +
                $"{Hours(o.PracticeLifetime)} after you made it, and then you can make a new one."));

        // Generated for today, so it avoids the clues of the days around it, the daily puzzle's included.
        var generated = await dailyPuzzle.GenerateUnsaved(null, null, ct);
        if (generated.IsFailed)
            return StatusCode(StatusCodes.Status500InternalServerError,
                new ErrorDto("No practice grid could be made right now. Please try again."));

        var practice = await grids.SaveTemporary(generated.Value, TemporaryGridKind.Practice, playerId,
            o.PracticeLifetime);
        var linkId = ShareIds.Encode(practice.Token);
        return Created($"/g/{linkId}", await ToDto(playerId, practice));
    }

    private async Task<PracticeGridDto> ToDto(Guid playerId, TemporaryGrid practice)
    {
        var played = (await playerGrids.Get(playerId, practice.Grid.Id)).FirstOrDefault();
        return new PracticeGridDto(
            ShareIds.Encode(practice.Token),
            practice.CreatedAt,
            practice.ExpiresAt,
            played?.Entries.Count(e => e != null) ?? 0,
            practice.Grid.Slots,
            played?.IsFinished ?? false,
            played?.Grade().Total ?? 0);
    }

    private ObjectResult Unavailable(string message) =>
        StatusCode(StatusCodes.Status503ServiceUnavailable, new ErrorDto(message));

    private static string Hours(TimeSpan lifetime) =>
        lifetime.TotalHours is var hours and >= 1 ? $"{Math.Round(hours)} hours" : $"{Math.Round(lifetime.TotalMinutes)} minutes";
}
