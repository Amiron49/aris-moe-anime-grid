using Aris.Moe.Anime.Grid.Auth;
using Aris.Moe.Anime.Grid.Discord;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Aris.Moe.Anime.Grid.Controllers;

/// <summary>
/// The Discord servers that set up the bot and its recent posts. For admins (an admin account or the X-Admin-Key header).
/// </summary>
[ApiController]
// Not "admin/discord": that path belongs to the admin page of the app.
[Route("admin/discord-servers")]
[Authorize(Policy = AdminKey.Policy)]
[Produces("application/json")]
public class AdminDiscordController(AdminDiscordService discord, DiscordOutboxSignal signal) : ControllerBase
{
    /// <summary>
    /// Every server with its settings and post counts, and the most recent posts (sent ones are kept for 7 days).
    /// Server and channel names come from Discord and are cached for a few hours.
    /// </summary>
    /// <param name="q">Part of a server or channel name, or an ID. Filters servers and their posts.</param>
    /// <param name="failedOnly">Only posts that were given up on.</param>
    /// <param name="maxPosts">1 to 200, default 50.</param>
    [HttpGet]
    [ProducesResponseType<AdminDiscordDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<AdminDiscordDto>> Get(string? q, bool? failedOnly, int? maxPosts, CancellationToken ct) =>
        Ok(await discord.Overview(q, failedOnly ?? false, maxPosts ?? 50, ct));

    /// <summary>
    /// Sends a failed or waiting post again, to the server's current channel. 409 if it was already sent or the server
    /// has no channel.
    /// </summary>
    [HttpPost("posts/{id:guid}/retry")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Retry(Guid id, CancellationToken ct) =>
        await discord.Retry(id, signal, ct) ? NoContent() : Conflict();
}
