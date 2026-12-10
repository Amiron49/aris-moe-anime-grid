using Aris.Moe.Anime.Grid.Core;
using Aris.Moe.Anime.Grid.Dtos;
using Aris.Moe.Anime.Grid.Services;
using Aris.Moe.Anime.Grid.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Aris.Moe.Anime.Grid.Controllers;

[ApiController]
[Route("anime")]
[Produces("application/json")]
public class AnimeController(IAnimeSearch search, PlayerGridService playerGrids) : ControllerBase
{
    public const int MaxResults = 20;

    /// <summary>
    /// Searches all anime by title or synonym. Returns only the title, cover and year. The year is left out on days whose
    /// grid has a date-related requirement.
    /// </summary>
    /// <param name="q">At least 2 characters; shorter queries return an empty list.</param>
    /// <param name="max">1 to 20, default 10.</param>
    /// <param name="date">The puzzle date the search is for (today if none is given).</param>
    /// <param name="unlisted">The ID from an unlisted grid's link, when the search is for that grid instead.</param>
    [HttpGet("search")]
    [EnableRateLimiting(RateLimits.Search)]
    [ProducesResponseType<AnimeSearchResultDto[]>(StatusCodes.Status200OK)]
    public async Task<ActionResult<AnimeSearchResultDto[]>> Search(string? q, int? max, DateOnly? date, string? unlisted)
    {
        var limit = Math.Clamp(max ?? 10, 1, MaxResults);
        var results = await search.Find(q ?? string.Empty, limit);
        if (results.Length == 0)
            return Ok(Array.Empty<AnimeSearchResultDto>());

        var (target, _) = await playerGrids.Resolve(date, unlisted);
        var hideYear = target?.Grid.IsDateRelated ?? false;

        return Ok(results.Select(a => new AnimeSearchResultDto(
            a.Id,
            a.Title,
            string.IsNullOrEmpty(a.ImageUrl) ? null : a.ImageUrl,
            hideYear || a.Year <= 0 ? null : a.Year)).ToArray());
    }
}
