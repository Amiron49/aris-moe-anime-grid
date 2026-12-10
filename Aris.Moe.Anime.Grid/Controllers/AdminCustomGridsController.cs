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
/// Custom grids: made outside the daily schedule and shared by a direct link (/g/{link}). Plays of them never count
/// toward stats, streaks or leaderboards. For admins.
/// </summary>
[ApiController]
[Route("admin/grids")]
[Authorize(Policy = AdminKey.Policy)]
[Produces("application/json")]
public class AdminCustomGridsController(
    IDailyPuzzleService dailyPuzzle,
    IGridRepository gridRepository,
    AdminService admin,
    IOptionsMonitor<DailyPuzzleOptions> dailyOptions) : ControllerBase
{
    public const int MaxNameLength = 80;

    /// <summary>
    /// All custom grids, newest first.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<AdminCustomGridDto[]>(StatusCodes.Status200OK)]
    public async Task<ActionResult<AdminCustomGridDto[]>> List(CancellationToken ct)
    {
        var grids = await gridRepository.ListCustom();
        var stats = await admin.PuzzleStats(grids.Select(g => g.Grid.Id).ToArray(), ct);
        var result = new List<AdminCustomGridDto>();
        foreach (var grid in grids)
            result.Add(await Preview(grid, stats[grid.Grid.Id]));
        return Ok(result.ToArray());
    }

    /// <summary>
    /// Generates a custom grid. 400 for a bad cell minimum or name, 409 if no grid could be generated.
    /// </summary>
    [HttpPost]
    [ProducesResponseType<AdminCustomGridDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AdminCustomGridDto>> Create([FromBody] AdminCreateCustomGridRequest request,
        CancellationToken ct)
    {
        var max = dailyOptions.CurrentValue.MaxMatchesPerCell;
        if (request.MinMatches is { } m && (m < 1 || m >= max))
            return BadRequest(new ErrorDto($"The cell minimum must be between 1 and {max - 1}."));
        var name = string.IsNullOrWhiteSpace(request.Name) ? null : request.Name.Trim();
        if (name is { Length: > MaxNameLength })
            return BadRequest(new ErrorDto($"The name can be at most {MaxNameLength} characters."));

        var result = await dailyPuzzle.GenerateCustom(AdminDailyController.Request(request.Mode, request.MinMatches), name, ct);
        if (result.IsFailed)
            return Conflict(new ErrorDto(string.Join("; ", result.Errors.Select(e => e.Message))));

        var stats = await admin.PuzzleStats([result.Value.Grid.Id], ct);
        return Created($"/g/{ShareIds.Encode(result.Value.Grid.Id)}", await Preview(result.Value, stats[result.Value.Grid.Id]));
    }

    /// <summary>
    /// Takes a custom grid down: its link stops working. Plays of it are kept but stay out of stats.
    /// </summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id) =>
        await gridRepository.DeleteCustom(id) ? NoContent() : NotFound();

    private async Task<AdminCustomGridDto> Preview(CustomGrid custom, AdminPuzzleStatsDto stats)
    {
        var grid = custom.Grid;
        var matches = await dailyPuzzle.PossibleMatches(grid);
        var difficulty = await dailyPuzzle.Difficulty(grid);
        return new AdminCustomGridDto(
            grid.Id,
            ShareIds.Encode(grid.Id),
            custom.Name,
            custom.CreatedAt,
            grid.Columns.Select(AdminDailyController.ToDto).ToArray(),
            grid.Rows.Select(AdminDailyController.ToDto).ToArray(),
            matches.Select((count, index) =>
                new AdminCellPreviewDto(index, count, AdminDailyController.Percent(difficulty.Cells[index]))).ToArray(),
            stats,
            AdminDailyController.Percent(difficulty.Grid));
    }
}
