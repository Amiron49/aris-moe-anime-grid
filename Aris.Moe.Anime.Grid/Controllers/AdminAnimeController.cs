using Aris.Moe.Anime.Grid.Auth;
using Aris.Moe.Anime.Grid.Dtos;
using Aris.Moe.Anime.Grid.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Aris.Moe.Anime.Grid.Controllers;

/// <summary>
/// Look up any anime and everything the game knows about it. For admins (an admin account or the X-Admin-Key header).
/// </summary>
[ApiController]
[Route("admin/anime")]
[Authorize(Policy = AdminKey.Policy)]
[Produces("application/json")]
public class AdminAnimeController(AdminAnimeService anime) : ControllerBase
{
    /// <summary>
    /// Finds anime, playable or not.
    /// </summary>
    /// <param name="q">An ID (the app's, MyAnimeList's or AniList's), a MyAnimeList or AniList link, or part of a title or synonym.</param>
    /// <param name="max">1 to 50, default 25.</param>
    [HttpGet]
    [ProducesResponseType<AdminAnimeSearchResultDto[]>(StatusCodes.Status200OK)]
    public async Task<ActionResult<AdminAnimeSearchResultDto[]>> Search(string? q, int? max) =>
        Ok(await anime.Search(q, Math.Clamp(max ?? 25, 1, AdminAnimeService.MaxResults)));

    /// <summary>
    /// Every fact about one anime: its data, whether it's playable, its popularity and rarity, and the clues it satisfies.
    /// May make one AniList request for anime outside the popularity list.
    /// </summary>
    [HttpGet("{id:int}")]
    [ProducesResponseType<AdminAnimeDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AdminAnimeDto>> Get(int id, CancellationToken ct) =>
        await anime.Inspect(id, ct) is { } dto ? Ok(dto) : NotFound();
}
