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
/// Generate, preview and replace daily grids. For admins (an admin account or the X-Admin-Key header).
/// </summary>
[ApiController]
[Route("admin/daily")]
[Authorize(Policy = AdminKey.Policy)]
[Produces("application/json")]
public class AdminDailyController(
    IDailyPuzzleService dailyPuzzle,
    IGridRepository gridRepository,
    IPuzzleClock clock,
    ILaunchCutoff cutoff,
    AdminService admin,
    GridDrafts drafts,
    IOptionsMonitor<DailyPuzzleOptions> dailyOptions) : ControllerBase
{
    /// <summary>
    /// Scheduled grids between two dates (default: today to a week ahead).
    /// </summary>
    [HttpGet]
    [ProducesResponseType<AdminDailyPreviewDto[]>(StatusCodes.Status200OK)]
    public async Task<ActionResult<AdminDailyPreviewDto[]>> List(DateOnly? from, DateOnly? to)
    {
        var start = from ?? clock.Today;
        var end = to ?? start.AddDays(7);
        var schedule = await gridRepository.GetSchedule(start, end);

        var result = new List<AdminDailyPreviewDto>();
        foreach (var scheduled in schedule)
            result.Add(await Preview(scheduled.Date, scheduled.Grid));
        return Ok(result.ToArray());
    }

    /// <summary>
    /// The grid of a date, with how many anime match each cell.
    /// </summary>
    [HttpGet("{date}")]
    [ProducesResponseType<AdminDailyPreviewDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AdminDailyPreviewDto>> Get(DateOnly date)
    {
        var grid = await gridRepository.GetByDate(date);
        return grid == null ? NotFound() : Ok(await Preview(date, grid));
    }

    /// <summary>
    /// Generates and assigns a grid if the date has none. 409 if it already has one.
    /// </summary>
    /// <param name="draftId">A draft (from <c>POST /admin/drafts</c>) to use instead of generating a new grid. 404 if it
    /// has expired or was already used. Mode and minimum are ignored then.</param>
    /// <param name="mode">Normal (default) or Hardest: the hardest grid that still keeps every cell limit.</param>
    /// <param name="minMatches">Cell minimum for this grid instead of the configured one (no random drop). 400 if it is
    /// not between 1 and the cell maximum.</param>
    [HttpPost("{date}/generate")]
    [ProducesResponseType<AdminDailyPreviewDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AdminDailyPreviewDto>> Generate(DateOnly date, Guid? draftId, GridGenerationMode? mode,
        int? minMatches, CancellationToken ct)
    {
        if (InvalidMinimum(minMatches, dailyOptions.CurrentValue) is { } invalid)
            return invalid;
        var draft = draftId is { } id ? await drafts.Get(id) : null;
        if (draftId != null && draft == null)
            return NotFound(AdminDraftsController.DraftGone);

        var result = draft != null
            ? await dailyPuzzle.ScheduleForDate(date, draft, ct)
            : await dailyPuzzle.GenerateForDate(date, Request(mode, minMatches), ct);
        if (result.IsFailed)
            return Conflict(new ErrorDto(string.Join("; ", result.Errors.Select(e => e.Message))));
        if (draft != null)
            await drafts.Keep(draft.Id);

        return Created($"/admin/daily/{date:yyyy-MM-dd}", await Preview(date, result.Value));
    }

    /// <summary>
    /// Replaces the grid of a date with a new one. 409 if it has already been played, unless <paramref name="force"/>
    /// is set: then the old grid's plays are voided. They are kept in the database but drop out of the archive, stats,
    /// leaderboards and share links, and players get the new grid fresh.
    /// </summary>
    /// <param name="draftId">A draft to use instead of generating a new grid, as for generate.</param>
    /// <param name="mode">Normal (default) or Hardest, as for generate.</param>
    /// <param name="minMatches">Cell minimum for the new grid, as for generate.</param>
    [HttpPut("{date}/replace")]
    [ProducesResponseType<AdminDailyPreviewDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<AdminDailyPreviewDto>> Replace(DateOnly date, bool force, Guid? draftId,
        GridGenerationMode? mode, int? minMatches, CancellationToken ct)
    {
        if (InvalidMinimum(minMatches, dailyOptions.CurrentValue) is { } invalid)
            return invalid;
        var draft = draftId is { } id ? await drafts.Get(id) : null;
        if (draftId != null && draft == null)
            return NotFound(AdminDraftsController.DraftGone);

        var result = draft != null
            ? await dailyPuzzle.ReplaceForDate(date, force, draft, ct)
            : await dailyPuzzle.ReplaceForDate(date, force, Request(mode, minMatches), ct);
        if (result.IsFailed)
        {
            var message = string.Join("; ", result.Errors.Select(e => e.Message));
            return result.HasError<GridAlreadyPlayedError>()
                ? Conflict(new ErrorDto(message))
                : StatusCode(StatusCodes.Status500InternalServerError, new ErrorDto(message));
        }

        if (draft != null)
            await drafts.Keep(draft.Id);
        return Ok(await Preview(date, result.Value.Grid));
    }

    /// <summary>
    /// The launch cutoff: the first puzzle date players can see. Earlier grids are hidden, not deleted.
    /// </summary>
    [HttpGet("/admin/launch-cutoff")]
    [ProducesResponseType<AdminLaunchCutoffDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<AdminLaunchCutoffDto>> GetCutoff(CancellationToken ct) =>
        Ok(new AdminLaunchCutoffDto(await cutoff.Get(ct)));

    /// <summary>
    /// Sets the launch cutoff. Null shows every date again.
    /// </summary>
    [HttpPut("/admin/launch-cutoff")]
    [ProducesResponseType<AdminLaunchCutoffDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<AdminLaunchCutoffDto>> SetCutoff([FromBody] AdminLaunchCutoffDto request,
        CancellationToken ct)
    {
        await cutoff.Set(request.FirstVisibleDate, ct);
        return Ok(new AdminLaunchCutoffDto(await cutoff.Get(ct)));
    }

    internal static GridGenerationRequest Request(GridGenerationMode? mode, int? minMatches) =>
        new(mode ?? GridGenerationMode.Normal, minMatches);

    internal static ActionResult? InvalidMinimum(int? minMatches, DailyPuzzleOptions options)
    {
        var max = options.MaxMatchesPerCell;
        return minMatches is { } m && (m < 1 || m >= max)
            ? new BadRequestObjectResult(new ErrorDto($"The cell minimum must be between 1 and {max - 1}."))
            : null;
    }

    private async Task<AdminDailyPreviewDto> Preview(DateOnly date, GridDefinition grid)
    {
        var matches = await dailyPuzzle.PossibleMatches(grid);
        var difficulty = await dailyPuzzle.Difficulty(grid);
        var stats = await admin.PuzzleStats([grid.Id], HttpContext.RequestAborted);
        return new AdminDailyPreviewDto(
            date,
            grid.Id,
            await gridRepository.HasBeenPlayed(grid.Id),
            grid.Columns.Select(ToDto).ToArray(),
            grid.Rows.Select(ToDto).ToArray(),
            matches.Select((count, index) => new AdminCellPreviewDto(index, count, Percent(difficulty.Cells[index]))).ToArray(),
            stats[grid.Id],
            Percent(difficulty.Grid));
    }

    internal static int Percent(double value) => (int)Math.Round(100 * value, MidpointRounding.AwayFromZero);

    internal static AdminRestrictionDto ToDto(IAnimeRestriction r) =>
        new(r.RestrictionDefinition.Name, r.Identity, r.Explain(), r.Describe());
}
