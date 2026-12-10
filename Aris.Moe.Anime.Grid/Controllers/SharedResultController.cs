using System.Text;
using System.Text.Encodings.Web;
using System.Text.RegularExpressions;
using Aris.Moe.Anime.Grid.Core.Daily;
using Aris.Moe.Anime.Grid.Core.Grid;
using Aris.Moe.Anime.Grid.Core.Scoring;
using Aris.Moe.Anime.Grid.Discord;
using Aris.Moe.Anime.Grid.Dtos;
using Aris.Moe.Anime.Grid.Rendering;
using Aris.Moe.Anime.Grid.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.Controllers;

/// <summary>
/// Share links of finished grids. Anyone with the link sees the score, mistakes and rarity of each cell, never the anime,
/// unless they finished that day's grid themselves.
/// </summary>
[ApiController]
[Route("shared")]
[Produces("application/json")]
public partial class SharedResultController(
    IAnimeGridRepository grids,
    PlayerGridService gridDtos,
    PlayerIdentity player,
    IGridImageRenderer renderer,
    IPuzzleClock clock,
    ILaunchCutoff cutoff,
    IMemoryCache cache,
    IWebHostEnvironment environment,
    IOptionsMonitor<DiscordOptions> site) : ControllerBase
{
    /// <summary>
    /// A shared result. The anime are only included when the viewer played this grid or finished that day's grid.
    /// </summary>
    [HttpGet("{shareId}")]
    [ProducesResponseType<SharedResultDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SharedResultDto>> Get(string shareId)
    {
        var shared = await Load(shareId);
        if (shared == null)
            return NotFound(new ErrorDto("There is no shared result at this link."));

        var (grid, date, ownerId, ownerName) = shared;
        var state = await gridDtos.ToDto(date, grid);

        var viewer = player.CurrentPlayerId;
        var isMine = viewer == ownerId;
        var viewerFinished = isMine || (viewer is { } viewerId &&
            (await grids.Get(viewerId, grid.GridDefinition.Id)).Any(g => g.IsFinished));

        var cells = state.Cells.OrderBy(c => c.Index).Select(c => new SharedCellDto(
            c.Index,
            c.Anime == null ? null : c.Score,
            c.Anime == null ? null : c.Tier,
            viewerFinished ? c.Anime : null)).ToArray();

        return Ok(new SharedResultDto(date, ownerName, state.Size, state.Columns, state.Rows, cells, state.GuessCount,
            state.MistakeCount, state.GaveUp, state.TotalScore, state.MaxScore, viewerFinished, isMine,
            !viewerFinished && date <= clock.Today, date == clock.Today));
    }

    /// <summary>
    /// The link preview picture: the grid's labels with each cell in its rarity colour and score. No anime.
    /// </summary>
    [HttpGet("{shareId}/image.png")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FileContentResult))]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status404NotFound)]
    [ResponseCache(Duration = 86400)]
    public async Task<IActionResult> Image(string shareId, CancellationToken ct)
    {
        var png = await cache.GetOrCreateAsync(("share-image", shareId), async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(1);
            entry.Size = 1;
            var shared = await Load(shareId);
            if (shared == null)
                return null;
            var state = await gridDtos.ToDto(shared.Date, shared.Grid);
            var host = Uri.TryCreate(SiteUrl, UriKind.Absolute, out var url) ? url.Host : Request.Host.Host;
            return await renderer.RenderPng(SpoilerFreeImage(state, shared.OwnerName, host), ct);
        });

        return png == null ? NotFound(new ErrorDto("There is no shared result at this link.")) : File(png, "image/png");
    }

    /// <summary>
    /// The site's page for a share link, with a link preview (title, summary, picture) that gives nothing away.
    /// </summary>
    [HttpGet("/r/{shareId}")]
    [ApiExplorerSettings(IgnoreApi = true)]
    [Produces("text/html")]
    public async Task<IActionResult> Page(string shareId)
    {
        var html = await IndexHtml();
        var shared = await Load(shareId);
        if (shared != null)
        {
            var state = await gridDtos.ToDto(shared.Date, shared.Grid);
            html = WithPreview(html, Title(state, shared.OwnerName), Description(state),
                $"{SiteUrl}/r/{shareId}", $"{SiteUrl}/shared/{shareId}/image.png");
        }

        return Content(html, "text/html; charset=utf-8");
    }

    /// <summary>
    /// The public address of the site, for absolute links in previews (behind the proxy the request may say http).
    /// </summary>
    private string SiteUrl => site.CurrentValue.SiteUrl.TrimEnd('/');

    /// <summary>
    /// The shared grid, unless it is from before the launch cutoff.
    /// </summary>
    private async Task<SharedGrid?> Load(string shareId)
    {
        var shared = ShareIds.Decode(shareId) is { } id ? await grids.GetShared(id) : null;
        return shared == null || await cutoff.IsHidden(shared.Date) ? null : shared;
    }

    public static string Title(GridStateDto grid, string? playerName) =>
        $"{playerName ?? "Someone"} {(grid.GaveUp ? "played" : "finished")} Anime Grid {grid.Date:yyyy-MM-dd}";

    /// <summary>
    /// The same lines as the Discord post: summary, then one emoji row per grid row.
    /// </summary>
    public static string Description(GridStateDto grid) =>
        string.Join('\n', [DiscordPosts.Summary(grid), .. DiscordPosts.EmojiRows(grid), "Can you beat it?"]);

    public static GridImage SpoilerFreeImage(GridStateDto grid, string? playerName, string host)
    {
        var cells = grid.Cells.OrderBy(c => c.Index).Select(c => c.Anime == null
            ? new GridImageCell(null, null, null, null)
            : new GridImageCell(null, null, c.Score, c.Tier switch
            {
                RarityTier.Common => GridImageTier.Common,
                RarityTier.Uncommon => GridImageTier.Uncommon,
                RarityTier.Rare => GridImageTier.Rare,
                RarityTier.VeryRare => GridImageTier.VeryRare,
                _ => GridImageTier.Common
            })).ToArray();

        return new GridImage(
            Title(grid, playerName),
            grid.Columns.Select(c => c.Label).ToArray(),
            grid.Rows.Select(r => r.Label).ToArray(),
            cells,
            $"{DiscordPosts.Summary(grid)} · {host}");
    }

    /// <summary>
    /// Replaces the site-wide title, description and Open Graph / Twitter tags of index.html with the shared result's.
    /// </summary>
    public static string WithPreview(string html, string title, string description, string url, string image,
        string imageAlt = "The grid's cells coloured by rarity, without the anime")
    {
        var e = HtmlEncoder.Default;
        html = PreviewMeta().Replace(html, "");
        html = TitleTag().Replace(html, $"<title>{e.Encode(title)} · Anime Grid</title>");

        var tags = new StringBuilder();
        void Meta(string attribute, string key, string value) =>
            tags.Append($"  <meta {attribute}=\"{key}\" content=\"{e.Encode(value)}\">\n");
        Meta("name", "description", description);
        Meta("property", "og:type", "website");
        Meta("property", "og:site_name", "Anime Grid");
        Meta("property", "og:title", title);
        Meta("property", "og:description", description);
        Meta("property", "og:url", url);
        Meta("property", "og:image", image);
        Meta("property", "og:image:alt", imageAlt);
        Meta("name", "twitter:card", "summary_large_image");
        Meta("name", "twitter:title", title);
        Meta("name", "twitter:description", description);
        Meta("name", "twitter:image", image);

        var head = html.IndexOf("</head>", StringComparison.OrdinalIgnoreCase);
        return head < 0 ? html : html.Insert(head, tags.ToString());
    }

    private Task<string> IndexHtml() => ReadIndexHtml(environment);

    /// <summary>
    /// The built index.html, or a bare page where there is none (tests, backend-only runs).
    /// </summary>
    public static async Task<string> ReadIndexHtml(IWebHostEnvironment environment)
    {
        var file = environment.WebRootFileProvider.GetFileInfo("index.html");
        if (!file.Exists)
            return "<!doctype html><html><head><title>Anime Grid</title></head><body><app-root></app-root></body></html>";
        await using var stream = file.CreateReadStream();
        using var reader = new StreamReader(stream);
        return await reader.ReadToEndAsync();
    }

    [GeneratedRegex("""<meta\s+(?:property|name)="(?:og:[^"]*|twitter:[^"]*|description)"[^>]*>\s*""", RegexOptions.IgnoreCase)]
    private static partial Regex PreviewMeta();

    [GeneratedRegex("<title>.*?</title>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex TitleTag();
}
