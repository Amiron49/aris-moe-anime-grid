using System.Security.Claims;
using Aris.Moe.Anime.Grid.Core;
using Aris.Moe.Anime.Grid.Core.Anime;
using Aris.Moe.Anime.Grid.Core.Grid;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;

namespace Aris.Moe.Anime.Grid.Controllers;

[ApiController]
[Route("[controller]")]
public class DailyAnimeGridController(
    IGridRepository gridRepository,
    IAnimeGridRepository userGridRepository,
    IAnimeRepository animeRepository) : Controller
{
    [HttpGet]
    public async Task<ActionResult<AnimeGrid>> Get(DateOnly? date)
    {
        var targetDate = date ?? DateOnly.FromDateTime(DateTime.UtcNow);
        var gridDefinition = await gridRepository.GetByDate(targetDate);

        if (gridDefinition == null)
            return NotFound("No grid definition found for this date.");

        var userId = await GetOrCreateUserId();
        var userGrids = await userGridRepository.Get(userId, gridDefinition.Id);
        var userGrid = userGrids.FirstOrDefault();

        if (userGrid == null)
        {
            userGrid = new AnimeGrid(Guid.NewGuid(), gridDefinition, []);
            await userGridRepository.Insert(userId, userGrid);
        }

        return Ok(userGrid);
    }

    [HttpPost("SetCell")]
    public async Task<ActionResult<ResultResponse>> SetCell(int index, int animeId, DateOnly? date)
    {
        var targetDate = date ?? DateOnly.FromDateTime(DateTime.UtcNow);
        var gridDefinition = await gridRepository.GetByDate(targetDate);

        if (gridDefinition == null)
            return NotFound(new ResultResponse(FluentResults.Result.Fail("No grid definition found for this date.")));

        var userId = await GetOrCreateUserId();
        var userGrids = await userGridRepository.Get(userId, gridDefinition.Id);
        var userGrid = userGrids.FirstOrDefault();

        if (userGrid == null)
        {
            userGrid = new AnimeGrid(Guid.NewGuid(), gridDefinition, []);
            await userGridRepository.Insert(userId, userGrid);
        }

        var allAnime = await animeRepository.GetAll();
        var anime = allAnime.FirstOrDefault(a => a.Id == animeId);

        if (anime == null)
            return NotFound(new ResultResponse(FluentResults.Result.Fail($"Anime with ID {animeId} not found.")));

        var result = userGrid.TrySet(index, anime);

        if (result.IsSuccess)
        {
            await userGridRepository.Update(userGrid);
        }

        return Ok(new ResultResponse(result));
    }

    private async Task<Guid> GetOrCreateUserId()
    {
        var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier);

        if (userIdClaim != null && Guid.TryParse(userIdClaim.Value, out var userId))
        {
            return userId;
        }

        userId = Guid.NewGuid();
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId.ToString())
        };

        var claimsIdentity = new ClaimsIdentity(claims, "Cookies");
        await HttpContext.SignInAsync("Cookies", new ClaimsPrincipal(claimsIdentity));

        return userId;
    }
}
