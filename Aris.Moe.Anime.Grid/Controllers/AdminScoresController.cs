using Aris.Moe.Anime.Grid.Auth;
using Aris.Moe.Anime.Grid.Dtos;
using Aris.Moe.Anime.Grid.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Aris.Moe.Anime.Grid.Controllers;

/// <summary>
/// Recalculate stored cell scores after the scoring formula or popularity data changed. For admins (an admin account or
/// the X-Admin-Key header).
/// </summary>
[ApiController]
[Route("admin/scores/recalculation")]
[Authorize(Policy = AdminKey.Policy)]
[Produces("application/json")]
public class AdminScoresController(ScoreRecalculationService recalculation) : ControllerBase
{
    /// <summary>
    /// The running or last recalculation.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<ScoreRecalculationStatusDto>(StatusCodes.Status200OK)]
    public ActionResult<ScoreRecalculationStatusDto> Get() => Ok(recalculation.Status);

    /// <summary>
    /// Starts recalculating every stored cell score with the current formula and popularity, in the background and in
    /// batches. 409 while one is already running.
    /// </summary>
    [HttpPost]
    [ProducesResponseType<ScoreRecalculationStatusDto>(StatusCodes.Status202Accepted)]
    [ProducesResponseType<ScoreRecalculationStatusDto>(StatusCodes.Status409Conflict)]
    public ActionResult<ScoreRecalculationStatusDto> Start() =>
        recalculation.TryStart(out var status)
            ? Accepted(status)
            : Conflict(status);
}
