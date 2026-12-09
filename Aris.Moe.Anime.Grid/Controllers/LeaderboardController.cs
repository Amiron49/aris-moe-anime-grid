using Aris.Moe.Anime.Grid.Core.Daily;
using Aris.Moe.Anime.Grid.Core.Players;
using Aris.Moe.Anime.Grid.Dtos;
using Aris.Moe.Anime.Grid.Services;
using Microsoft.AspNetCore.Mvc;

namespace Aris.Moe.Anime.Grid.Controllers;

/// <summary>
/// Leaderboards of signed-in players with a display name.
/// </summary>
[ApiController]
[Route("DailyAnimeGrid/Leaderboard")]
[Produces("application/json")]
public class LeaderboardController(
    ILeaderboardRepository leaderboards,
    IPuzzleClock clock,
    PlayerIdentity identity,
    ILaunchCutoff cutoff)
    : ControllerBase
{
    public const int MaxLines = 100;

    /// <summary>
    /// The leaderboard of one day (by default today), or of the 7 or 30 days ending on that day.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<LeaderboardDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<LeaderboardDto>> Get([FromQuery] LeaderboardPeriod period = LeaderboardPeriod.Day,
        [FromQuery] DateOnly? date = null)
    {
        var to = date ?? clock.Today;
        if (to > clock.Today)
        {
            ModelState.AddModelError(nameof(date), "That puzzle isn't out yet.");
            return ValidationProblem(ModelState);
        }

        var from = period switch
        {
            LeaderboardPeriod.Week => to.AddDays(-6),
            LeaderboardPeriod.Month => to.AddDays(-29),
            _ => to
        };

        // Days before the launch cutoff don't count (and a range that ends before it is empty).
        var lines = Leaderboard.Rank(await leaderboards.Results(await cutoff.ClampFrom(from), to));
        var me = identity.CurrentPlayerId;
        var top = lines.Take(MaxLines).Select(l => ToDto(l, me)).ToArray();
        var mine = lines.FirstOrDefault(l => l.PlayerId == me);

        return Ok(new LeaderboardDto(period, from, to, lines.Count, top, mine == null ? null : ToDto(mine, me)));
    }

    private static LeaderboardLineDto ToDto(LeaderboardLine line, Guid? me) =>
        new(line.Rank, line.DisplayName, line.Score, line.GuessCount, line.Played, line.PlayerId == me);
}
