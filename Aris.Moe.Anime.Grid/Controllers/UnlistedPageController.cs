using Aris.Moe.Anime.Grid.Core.Grid;
using Aris.Moe.Anime.Grid.Discord;
using Aris.Moe.Anime.Grid.Dtos;
using Aris.Moe.Anime.Grid.Rendering;
using Aris.Moe.Anime.Grid.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.Controllers;

/// <summary>
/// The page behind an unlisted grid's link (/g/{linkId}), with a link preview of its own: the grid's name as the title,
/// a blurb that says it's a special grid, and a picture of its clues with empty cells.
/// </summary>
[ApiController]
[Produces("application/json")]
public class UnlistedPageController(
    IGridRepository grids,
    IGridImageRenderer renderer,
    IMemoryCache cache,
    IWebHostEnvironment environment,
    IOptionsMonitor<DiscordOptions> site) : ControllerBase
{
    public const string FallbackTitle = "A special Anime Grid";

    public const string Description =
        "A one-off anime puzzle, shared by link. Fill the grid with anime that match each row and column. " +
        "Just for fun: it doesn't count for stats, streaks or the leaderboard.";

    /// <summary>
    /// The picture for the link preview: the grid's clues with empty cells.
    /// </summary>
    [HttpGet("/unlisted/{linkId}/image.png")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FileContentResult))]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status404NotFound)]
    [ResponseCache(Duration = 3600)]
    public async Task<IActionResult> Image(string linkId, CancellationToken ct)
    {
        var png = await cache.GetOrCreateAsync(("unlisted-image", linkId), async entry =>
        {
            // Short, so a rename shows up soon.
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10);
            entry.Size = 1;
            var unlisted = await Load(linkId);
            if (unlisted == null)
                return null;
            var host = Uri.TryCreate(SiteUrl, UriKind.Absolute, out var url) ? url.Host : Request.Host.Host;
            return await renderer.RenderPng(Picture(unlisted, host), ct);
        });

        return png == null ? NotFound(new ErrorDto("There is no grid at this link.")) : File(png, "image/png");
    }

    /// <summary>
    /// The site's page for an unlisted grid's link, with its own link preview.
    /// </summary>
    [HttpGet("/g/{linkId}")]
    [ApiExplorerSettings(IgnoreApi = true)]
    [Produces("text/html")]
    public async Task<IActionResult> Page(string linkId)
    {
        var html = await SharedResultController.ReadIndexHtml(environment);
        if (await Load(linkId) is { } unlisted)
            html = SharedResultController.WithPreview(html, Title(unlisted), Description, $"{SiteUrl}/g/{linkId}",
                $"{SiteUrl}/unlisted/{linkId}/image.png", "The grid's rows and columns, still empty");

        return Content(html, "text/html; charset=utf-8");
    }

    public static string Title(UnlistedGrid unlisted) => unlisted.Name ?? FallbackTitle;

    public static GridImage Picture(UnlistedGrid unlisted, string host)
    {
        var grid = unlisted.Grid;
        return new GridImage(
            Title(unlisted),
            grid.Columns.Select(c => c.Explain()).ToArray(),
            grid.Rows.Select(r => r.Explain()).ToArray(),
            Enumerable.Range(0, grid.Slots).Select(_ => new GridImageCell(null, null, null, null)).ToArray(),
            $"Special grid · {host}");
    }

    private string SiteUrl => site.CurrentValue.SiteUrl.TrimEnd('/');

    private async Task<UnlistedGrid?> Load(string linkId) =>
        ShareIds.Decode(linkId) is { } token ? await grids.GetUnlisted(token) : null;
}
