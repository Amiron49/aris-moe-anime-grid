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
/// Draft grids: generated for an admin to look at before anything is stored. A draft is kept by passing its ID to
/// a day's generate or replace (<see cref="AdminDailyController"/>) or to saving a special grid
/// (<see cref="AdminUnlistedController"/>). Drafts are stored for an hour (TemporaryGrids:DraftLifetime), then deleted unless kept. For
/// admins.
/// </summary>
[ApiController]
[Route("admin/drafts")]
[Authorize(Policy = AdminKey.Policy)]
[Produces("application/json")]
public class AdminDraftsController(
    IDailyPuzzleService dailyPuzzle,
    GridDrafts drafts,
    IOptionsMonitor<DailyPuzzleOptions> dailyOptions) : ControllerBase
{
    public static readonly ErrorDto DraftGone = new("This preview has expired or was already used. Generate a new one.");

    /// <summary>
    /// Generates a draft grid. Nothing is stored until it is kept.
    /// </summary>
    /// <param name="date">The day the grid is for, so it avoids the clues of the days around it (today if none is
    /// given, as for special grids).</param>
    /// <param name="mode">Normal (default) or Hardest: the hardest grid that still keeps every cell limit.</param>
    /// <param name="minMatches">Cell minimum for this grid instead of the configured one. 400 if it is not between 1 and
    /// the cell maximum.</param>
    [HttpPost]
    [ProducesResponseType<AdminGridDraftDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<AdminGridDraftDto>> Create(DateOnly? date, GridGenerationMode? mode, int? minMatches,
        CancellationToken ct)
    {
        if (AdminDailyController.InvalidMinimum(minMatches, dailyOptions.CurrentValue) is { } invalid)
            return invalid;

        var result = await dailyPuzzle.GenerateUnsaved(date, AdminDailyController.Request(mode, minMatches), ct);
        if (result.IsFailed)
            return StatusCode(StatusCodes.Status500InternalServerError,
                new ErrorDto(string.Join("; ", result.Errors.Select(e => e.Message))));

        var grid = result.Value;
        await drafts.Add(grid);
        var (columns, rows, cells, difficulty) = await Preview(dailyPuzzle, grid);
        return Ok(new AdminGridDraftDto(grid.Id, columns, rows, cells, difficulty));
    }

    /// <summary>
    /// What an admin sees of a grid: its clues, how many anime fit each cell, and how hard it is.
    /// </summary>
    internal static async Task<(AdminRestrictionDto[] Columns, AdminRestrictionDto[] Rows, AdminCellPreviewDto[] Cells,
        int Difficulty)> Preview(IDailyPuzzleService dailyPuzzle, GridDefinition grid)
    {
        var matches = await dailyPuzzle.PossibleMatches(grid);
        var difficulty = await dailyPuzzle.Difficulty(grid);
        return (
            grid.Columns.Select(AdminDailyController.ToDto).ToArray(),
            grid.Rows.Select(AdminDailyController.ToDto).ToArray(),
            matches.Select((count, index) =>
                new AdminCellPreviewDto(index, count, AdminDailyController.Percent(difficulty.Cells[index]))).ToArray(),
            AdminDailyController.Percent(difficulty.Grid));
    }
}
