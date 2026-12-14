using Aris.Moe.Anime.Grid.Dtos;
using Aris.Moe.Anime.Grid.Services;
using Microsoft.AspNetCore.Mvc;

namespace Aris.Moe.Anime.Grid.Controllers;

/// <summary>
/// Community votes on making a clue show up less often. Everyone can see them; players with an account can vote.
/// </summary>
[ApiController]
// Not "votes": that is the players' page, and a reload there must get the app, not this API.
[Route("nerf-votes")]
[Produces("application/json")]
public class VotesController(NerfVoteService votes, PlayerIdentity player) : ControllerBase
{
    /// <summary>
    /// Open votes and recently closed ones. The counts of an open vote stay hidden until it closes, so early votes don't
    /// sway later ones.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<NerfVotesDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<NerfVotesDto>> List(CancellationToken ct) =>
        Ok(await votes.ForPlayer(player.CurrentPlayerId, player.IsSignedIn, ct));

    /// <summary>
    /// Casts or changes the player's vote. 403 for guests: only players with an account can vote.
    /// </summary>
    [HttpPut("{id:guid}/ballot")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Cast(Guid id, CastNerfBallotRequest request, CancellationToken ct)
    {
        if (!player.IsSignedIn || player.CurrentPlayerId is not { } playerId)
            return StatusCode(StatusCodes.Status403Forbidden, new ErrorDto("Sign in with an account to vote."));

        return await votes.Cast(id, playerId, request.Level, ct) switch
        {
            NerfVoteService.Outcome.NotFound => NotFound(),
            NerfVoteService.Outcome.Closed => Conflict(new ErrorDto("This vote has already closed.")),
            NerfVoteService.Outcome.Invalid => BadRequest(new ErrorDto("That isn't one of the choices.")),
            _ => NoContent()
        };
    }
}
