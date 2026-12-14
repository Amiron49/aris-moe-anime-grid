using Aris.Moe.Anime.Grid.Auth;
using Aris.Moe.Anime.Grid.Dtos;
using Aris.Moe.Anime.Grid.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Aris.Moe.Anime.Grid.Controllers;

/// <summary>
/// Nerfs (clues that show up less often in new grids) and the community votes that set them. For admins (an admin
/// account or the X-Admin-Key header).
/// </summary>
[ApiController]
// Not "admin/nerfs" or "admin/votes": those paths belong to the admin pages of the app.
[Route("admin/clue-nerfs")]
[Authorize(Policy = AdminKey.Policy)]
[Produces("application/json")]
public class AdminNerfsController(NerfVoteService votes) : ControllerBase
{
    /// <summary>
    /// Clues the generator can pick whose label contains <paramref name="q"/>, with how many anime match them.
    /// </summary>
    /// <param name="q">Part of a label, like "drama" or "MAPPA".</param>
    /// <param name="max">1 to 50, default 20.</param>
    [HttpGet("clues")]
    [ProducesResponseType<AdminNerfClueDto[]>(StatusCodes.Status200OK)]
    public async Task<ActionResult<AdminNerfClueDto[]>> Clues(string? q, int? max, CancellationToken ct) =>
        Ok(await votes.SearchClues(q, max ?? 20, ct));

    /// <summary>
    /// The active nerfs.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<AdminNerfDto[]>(StatusCodes.Status200OK)]
    public async Task<ActionResult<AdminNerfDto[]>> Nerfs(CancellationToken ct) => Ok(await votes.Nerfs(ct));

    /// <summary>
    /// Sets how much less often a clue shows up (1 to 100, 100 bans it), or removes its nerf with 0.
    /// </summary>
    [HttpPut]
    [ProducesResponseType<AdminNerfDto[]>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<AdminNerfDto[]>> SetNerf(AdminSetNerfRequest request, CancellationToken ct) =>
        await votes.SetNerf(request, ct) switch
        {
            NerfVoteService.Outcome.Invalid => BadRequest(new ErrorDto("The percentage must be between 0 and 100.")),
            NerfVoteService.Outcome.UnknownClue => BadRequest(new ErrorDto("The generator doesn't know that clue.")),
            _ => Ok(await votes.Nerfs(ct))
        };

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteNerf(Guid id, CancellationToken ct) =>
        await votes.DeleteNerf(id, ct) == NerfVoteService.Outcome.Done ? NoContent() : NotFound();

    /// <summary>
    /// Every vote, newest first, with the turnout among accounts active in the last 7 days. The tally of a running vote
    /// is only included with <paramref name="revealRunning"/>.
    /// </summary>
    [HttpGet("/admin/clue-votes")]
    [ProducesResponseType<NerfVoteDto[]>(StatusCodes.Status200OK)]
    public async Task<ActionResult<NerfVoteDto[]>> Votes(bool? revealRunning, CancellationToken ct) =>
        Ok(await votes.All(revealRunning ?? false, ct));

    /// <summary>
    /// Opens a vote on a clue. 409 if one is already open for it.
    /// </summary>
    [HttpPost("/admin/clue-votes")]
    [ProducesResponseType<NerfVoteDto[]>(StatusCodes.Status201Created)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<NerfVoteDto[]>> Create(AdminCreateNerfVoteRequest request, CancellationToken ct)
    {
        var (outcome, _) = await votes.Create(request, ct);
        return outcome switch
        {
            NerfVoteService.Outcome.UnknownClue => BadRequest(new ErrorDto("The generator doesn't know that clue.")),
            NerfVoteService.Outcome.Invalid => BadRequest(new ErrorDto("The end must be in the future.")),
            NerfVoteService.Outcome.AlreadyOpen => Conflict(new ErrorDto("A vote on this clue is already open.")),
            _ => StatusCode(StatusCodes.Status201Created, await votes.All(false, ct))
        };
    }

    /// <summary>
    /// Closes a vote now and applies its result.
    /// </summary>
    [HttpPost("/admin/clue-votes/{id:guid}/close")]
    [ProducesResponseType<NerfVoteDto[]>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<NerfVoteDto[]>> Close(Guid id, CancellationToken ct) =>
        await votes.Close(id, ct) switch
        {
            NerfVoteService.Outcome.NotFound => NotFound(),
            NerfVoteService.Outcome.Closed => Conflict(new ErrorDto("This vote has already closed.")),
            _ => Ok(await votes.All(false, ct))
        };

    /// <summary>
    /// Deletes a vote and its ballots. A nerf it already set stays.
    /// </summary>
    [HttpDelete("/admin/clue-votes/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteVote(Guid id, CancellationToken ct) =>
        await votes.Delete(id, ct) == NerfVoteService.Outcome.Done ? NoContent() : NotFound();
}
