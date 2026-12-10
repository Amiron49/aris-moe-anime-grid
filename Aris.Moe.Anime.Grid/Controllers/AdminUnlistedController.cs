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
/// </summary>
[ApiController]
[Route("admin/unlisted")]
[Authorize(Policy = AdminKey.Policy)]
[Produces("application/json")]
public class AdminUnlistedController(
    IDailyPuzzleService dailyPuzzle,
    IGridRepository gridRepository,
    AdminService admin,
    IOptionsMonitor<DailyPuzzleOptions> dailyOptions) : ControllerBase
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
    /// Generates a new unlisted grid and returns it with its link ID.
    /// </summary>
    /// <param name="mode">Normal (default) or Hardest, as for daily grids.</param>
    /// <param name="minMatches">Cell minimum for this grid instead of the configured one, as for daily grids.</param>
    [HttpPost]
    [ProducesResponseType<AdminUnlistedGridDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<AdminUnlistedGridDto>> Create([FromBody] AdminCreateUnlistedGridRequest? request,
        GridGenerationMode? mode, int? minMatches, CancellationToken ct)
    {
        if (AdminDailyController.InvalidMinimum(minMatches, dailyOptions.CurrentValue) is { } invalid)
            return invalid;
        if (InvalidName(request?.Name) is { } badName)
            return badName;

        var result = await dailyPuzzle.GenerateUnlisted(AdminDailyController.Request(mode, minMatches), request?.Name, ct);
        if (result.IsFailed)
            return StatusCode(StatusCodes.Status500InternalServerError,
                new ErrorDto(string.Join("; ", result.Errors.Select(e => e.Message))));

        var stats = await admin.PuzzleStats([result.Value.Grid.Id], ct);
        return Created($"/admin/unlisted", await ToDto(result.Value, stats[result.Value.Grid.Id]));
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
        var grid = unlisted.Grid;
        var matches = await dailyPuzzle.PossibleMatches(grid);
        var difficulty = await dailyPuzzle.Difficulty(grid);
        return new AdminUnlistedGridDto(
            grid.Id,
            ShareIds.Encode(unlisted.Token),
            unlisted.CreatedAt,
            unlisted.Name,
            grid.Columns.Select(AdminDailyController.ToDto).ToArray(),
            grid.Rows.Select(AdminDailyController.ToDto).ToArray(),
            matches.Select((count, index) =>
                new AdminCellPreviewDto(index, count, AdminDailyController.Percent(difficulty.Cells[index]))).ToArray(),
            stats,
            AdminDailyController.Percent(difficulty.Grid));
    }
}
