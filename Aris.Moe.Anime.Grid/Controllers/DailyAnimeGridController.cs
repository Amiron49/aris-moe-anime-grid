using Aris.Moe.Anime.Grid.Core;
using Aris.Moe.Anime.Grid.Core.Anime;
using Aris.Moe.Anime.Grid.Core.Daily;
using Aris.Moe.Anime.Grid.Core.Errors;
using Aris.Moe.Anime.Grid.Core.Grid;
using Aris.Moe.Anime.Grid.Core.Scoring;
using Aris.Moe.Anime.Grid.Discord;
using Aris.Moe.Anime.Grid.Dtos;
using Aris.Moe.Anime.Grid.RateLimiting;
using Aris.Moe.Anime.Grid.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.Controllers;

/// <summary>
/// The player's side of the daily puzzle. The player is identified by the anonymous player cookie.
/// <para>
/// Every endpoint also plays unlisted grids (made by an admin, shared by link) when given the ID from the grid's link.
/// Those have no date, so their plays never reach the archive, stats, streaks, leaderboards or Discord.
/// </para>
/// </summary>
[ApiController]
[Route("[controller]")]
[Produces("application/json")]
public class DailyAnimeGridController(
    PlayerGridService playerGrids,
    IAnimeGridRepository gridRepository,
    IAnimeRepository animeRepository,
    IAnimeSearch search,
    IAnimeRarity rarity,
    PlayerIdentity player,
    GridFinishedNotifier finished,
    IPuzzleClock clock,
    TimeProvider timeProvider,
    IOptionsMonitor<LimitsOptions> limits) : ControllerBase
{
    /// <summary>
    /// The player's grid for a date (today if none is given), or for an unlisted grid.
    /// </summary>
    /// <param name="date">The puzzle date. Ignored when <paramref name="unlisted"/> is set.</param>
    /// <param name="unlisted">The ID from an unlisted grid's link.</param>
    [HttpGet]
    [ProducesResponseType<GridStateDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<GridStateDto>> Get(DateOnly? date, string? unlisted)
    {
        var (target, error) = await playerGrids.Resolve(date, unlisted);
        if (target == null)
            return NotFound(DateErrorDto(error));

        var grid = await playerGrids.LoadOrCreate(target.Grid);
        return Ok(await playerGrids.ToDto(target, grid));
    }

    /// <summary>
    /// Guesses an anime for a cell. Wrong guesses are counted too; a right guess locks the cell.
    /// </summary>
    [HttpPost("SetCell")]
    [EnableRateLimiting(RateLimits.Guess)]
    [ProducesResponseType<SetCellResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SetCellResponse>> SetCell([FromBody] SetCellRequest request, CancellationToken ct)
    {
        var (target, error) = await playerGrids.Resolve(request.Date, request.Unlisted);
        if (target == null)
            return NotFound(DateErrorDto(error));

        var grid = await playerGrids.LoadOrCreate(target.Grid);

        var anime = await animeRepository.Get(request.AnimeId);
        if (anime == null)
            return Ok(new SetCellResponse(false, false, "That anime doesn't exist.", await playerGrids.ToDto(target, grid)));
        // Search doesn't offer anime outside the pool, but a request can still name one. It isn't counted as a mistake.
        if (!PlayablePool.IsPlayable(anime, clock.Today))
            return Ok(new SetCellResponse(false, false, "That anime is too new to count yet.",
                await playerGrids.ToDto(target, grid)));

        // A cap on stored guesses, so no one grid can grow the database without end. Not counted either.
        var maxGuesses = limits.CurrentValue.MaxGuessesPerGrid;
        var canChange = target.IsPractice;
        if (maxGuesses > 0 && grid.GuessCount >= maxGuesses && (canChange ? !grid.GaveUp : !grid.IsFinished))
            return Ok(new SetCellResponse(false, false,
                $"That's {maxGuesses} guesses, the most one grid takes. You can still give up to see the answers.",
                await playerGrids.ToDto(target, grid)));

        // Only correct guesses are scored, so wrong guesses never cause an AniList lookup.
        var check = grid.Check(request.Index, anime, canChange);
        var cellScore = check.Correct ? await rarity.CellScore(anime, ct) : 0;
        var now = timeProvider.GetUtcNow();
        var wasFinished = grid.IsFinished;
        var outcome = grid.Guess(request.Index, anime, cellScore, now, canChange);

        if (outcome.Counted)
        {
            await gridRepository.Update(grid);
            await gridRepository.AddGuess(grid.Id, outcome, now);
            if (!wasFinished && grid.IsFinished && target.Date is { } date && player.CurrentPlayerId is { } playerId)
                await finished.Finished(playerId, date);
        }

        return Ok(new SetCellResponse(
            outcome.Correct,
            outcome.Counted,
            outcome.Correct ? null : UserMessage(outcome.Result),
            await playerGrids.ToDto(target, grid)));
    }

    /// <summary>
    /// Removes the pick from a cell. Only on practice grids, whose picks can be changed until the player gives up
    /// (also once every cell is filled; then the grid is open again). Picking a filled cell there replaces its pick.
    /// </summary>
    [HttpPost("ClearCell")]
    [EnableRateLimiting(RateLimits.Guess)]
    [ProducesResponseType<GridStateDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<GridStateDto>> ClearCell([FromBody] ClearCellRequest request)
    {
        var (target, error) = await playerGrids.Resolve(null, request.Unlisted);
        if (target == null)
            return NotFound(DateErrorDto(error));
        if (!target.IsPractice)
            return BadRequest(new ErrorDto("Picks can only be changed on practice grids."));

        var grid = await playerGrids.LoadOrCreate(target.Grid);
        var cleared = grid.Clear(request.Index);
        if (cleared.IsFailed)
            return BadRequest(new ErrorDto(UserMessage(cleared)));

        await gridRepository.Update(grid);
        return Ok(await playerGrids.ToDto(target, grid));
    }

    /// <summary>
    /// Ends the round. Empty cells stay empty.
    /// </summary>
    [HttpPost("GiveUp")]
    [ProducesResponseType<GridStateDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<GridStateDto>> GiveUp([FromBody] GiveUpRequest request)
    {
        var (target, error) = await playerGrids.Resolve(request.Date, request.Unlisted);
        if (target == null)
            return NotFound(DateErrorDto(error));

        var grid = await playerGrids.LoadOrCreate(target.Grid);
        if (grid.GiveUp(timeProvider.GetUtcNow()).IsSuccess)
        {
            await gridRepository.Update(grid);
            if (target.Date is { } date && player.CurrentPlayerId is { } playerId)
                await finished.Finished(playerId, date);
        }

        return Ok(await playerGrids.ToDto(target, grid));
    }

    /// <summary>
    /// Some valid answers for each cell. Only available once the player's grid is finished.
    /// </summary>
    [HttpGet("Reveal")]
    [ProducesResponseType<RevealDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RevealDto>> Reveal(DateOnly? date, string? unlisted, CancellationToken ct)
    {
        var (target, error) = await playerGrids.Resolve(date, unlisted);
        if (target == null)
            return NotFound(DateErrorDto(error));

        var definition = target.Grid;
        var grid = await playerGrids.LoadExisting(definition);
        if (grid is not { IsFinished: true })
            return StatusCode(StatusCodes.Status403Forbidden, new ErrorDto("Finish the grid first."));

        var cells = new Task<RevealCellDto>[definition.Slots];
        for (var i = 0; i < definition.Slots; i++)
        {
            var (column, row) = definition.GetByIndex((uint)i)!.Value;
            cells[i] = RevealCell(i, await search.Matches(column, row), ct);
        }

        return Ok(new RevealDto(target.Date, await Task.WhenAll(cells)));
    }

    /// <summary>
    /// The 3 best-known answers (the lowest scores) and the 2 most obscure ones (the highest), each group from low to high
    /// score. A cell with <see cref="RevealExamples"/> or fewer answers shows all of them in one group.
    /// </summary>
    private async Task<RevealCellDto> RevealCell(int index, AnimeInfo[] matches, CancellationToken ct)
    {
        // Scored exactly like a guess, so the numbers match what a player would have got. Outside the popularity top
        // list that is one AniList lookup, cached in memory and the same for every player, so only the first reveal
        // of the day makes them.
        var allShown = matches.Length <= RevealExamples;
        var picks = allShown
            ? matches.Select(a => (Anime: a, Obscure: false))
            : matches.Take(3).Select(a => (Anime: a, Obscure: false))
                .Concat(matches.TakeLast(2).Select(a => (Anime: a, Obscure: true)));

        var examples = await Task.WhenAll(picks.Select(async pick =>
        {
            var score = await rarity.CellScore(pick.Anime, ct);
            return new RevealExampleDto(pick.Anime.Id, pick.Anime.Title, PlayerGridService.ToAnimeDto(pick.Anime).CoverUrl,
                score, rarity.Tier(score), pick.Obscure, pick.Anime.MalId, pick.Anime.AniListId);
        }));

        return new RevealCellDto(index, matches.Length,
            examples.OrderBy(e => e.Obscure).ThenBy(e => e.Score).ThenBy(e => e.Title, StringComparer.Ordinal).ToArray());
    }

    private const int RevealExamples = 5;

    private static ErrorDto DateErrorDto(PlayerGridService.DateError error) => error switch
    {
        PlayerGridService.DateError.Future => new ErrorDto("That puzzle isn't out yet."),
        PlayerGridService.DateError.NoUnlistedGrid => new ErrorDto("This grid link doesn't work. It may have been turned off."),
        _ => new ErrorDto("There is no grid for this date.")
    };

    private static string UserMessage(FluentResults.IResultBase result) =>
        result.Errors.OfType<UserFacingError>().FirstOrDefault()?.Message ?? "Something went wrong.";
}
