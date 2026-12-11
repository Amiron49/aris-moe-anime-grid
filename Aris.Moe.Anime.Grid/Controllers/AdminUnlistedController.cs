using Aris.Moe.Anime.Grid.Auth;
using Aris.Moe.Anime.Grid.Core.Daily;
using Aris.Moe.Anime.Grid.Core.Grid;
using Aris.Moe.Anime.Grid.Dtos;
using Aris.Moe.Anime.Grid.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.Controllers;

/// <summary>
/// Unlisted grids: made by an admin outside the daily schedule and played by anyone with the link (/g/{linkId}). They
/// have no date, so their plays never count for the archive, stats, streaks or leaderboards. For admins.
/// <para>
/// Making one takes two steps: generate a draft to look at (<see cref="AdminDraftsController"/>), then save it here.
/// Only a saved grid is stored and gets a link.
/// </para>
/// </summary>
[ApiController]
[Route("admin/unlisted")]
[Authorize(Policy = AdminKey.Policy)]
[Produces("application/json")]
public class AdminUnlistedController(
    IDailyPuzzleService dailyPuzzle,
    IGridRepository gridRepository,
    AdminService admin,
    GridDrafts drafts) : ControllerBase
{
    public const int MaxNameLength = 100;

    /// <summary>
    /// Every unlisted grid, newest first, with how it has been played.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<AdminUnlistedGridDto[]>(StatusCodes.Status200OK)]
    public async Task<ActionResult<AdminUnlistedGridDto[]>> List(CancellationToken ct)
    {
        var grids = await gridRepository.ListUnlisted();
        var stats = await admin.PuzzleStats(grids.Select(g => g.Grid.Id).ToArray(), ct);

        var result = new List<AdminUnlistedGridDto>();
        foreach (var grid in grids)
            result.Add(await ToDto(grid, stats[grid.Grid.Id]));
        return Ok(result.ToArray());
    }

    /// <summary>
    /// Saves a draft as a permanent unlisted grid and returns it with its link ID. 404 if the draft is unknown, expired
    /// or already saved.
    /// </summary>
    [HttpPost]
    [ProducesResponseType<AdminUnlistedGridDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AdminUnlistedGridDto>> Create([FromBody] AdminCreateUnlistedGridRequest request,
        CancellationToken ct)
    {
        if (InvalidName(request.Name) is { } badName)
            return badName;
        if (await drafts.Get(request.DraftId) is not { } draft)
            return NotFound(AdminDraftsController.DraftGone);

        // Kept first, so a double click can't save it twice.
        if (!await drafts.Keep(request.DraftId))
            return NotFound(AdminDraftsController.DraftGone);
        var unlisted = await gridRepository.SaveUnlisted(draft, request.Name);

        var stats = await admin.PuzzleStats([unlisted.Grid.Id], ct);
        return Created($"/admin/unlisted", await ToDto(unlisted, stats[unlisted.Grid.Id]));
    }

    /// <summary>
    /// Renames an unlisted grid. Players see the name as the grid's title; an empty name removes it.
    /// </summary>
    [HttpPut("{gridId:guid}/name")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Rename(Guid gridId, [FromBody] AdminRenameUnlistedGridRequest request)
    {
        if (InvalidName(request.Name) is { } badName)
            return badName;
        return await gridRepository.RenameUnlisted(gridId, request.Name) ? NoContent() : NotFound();
    }

    /// <summary>
    /// Turns off an unlisted grid's link. An unplayed grid is deleted; a played one is kept with its plays but can't be
    /// opened any more.
    /// </summary>
    [HttpDelete("{gridId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid gridId) =>
        await gridRepository.DeleteUnlisted(gridId) ? NoContent() : NotFound();

    private static BadRequestObjectResult? InvalidName(string? name) =>
        name?.Trim() is { Length: > MaxNameLength }
            ? new BadRequestObjectResult(new ErrorDto($"The name can be at most {MaxNameLength} characters."))
            : null;

    private async Task<AdminUnlistedGridDto> ToDto(UnlistedGrid unlisted, AdminPuzzleStatsDto stats)
    {
        var (columns, rows, cells, difficulty) = await AdminDraftsController.Preview(dailyPuzzle, unlisted.Grid);
        return new AdminUnlistedGridDto(unlisted.Grid.Id, ShareIds.Encode(unlisted.Token), unlisted.CreatedAt,
            unlisted.Name, columns, rows, cells, stats, difficulty);
    }
}
