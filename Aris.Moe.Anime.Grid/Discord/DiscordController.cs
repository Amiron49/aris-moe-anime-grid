using System.Text.Json;
using System.Text.Json.Nodes;
using Aris.Moe.Anime.Grid.DataAccess;
using Aris.Moe.Anime.Grid.DataAccess.Models;
using Aris.Moe.Anime.Grid.RateLimiting;
using Aris.Moe.Anime.Grid.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.Discord;

/// <param name="Username">The Discord user the link is for.</param>
/// <param name="AlreadyLinked">This browser's player is already linked to that Discord user.</param>
public record DiscordLinkPreviewDto(string Username, DateTimeOffset ExpiresAt, bool AlreadyLinked);

public record DiscordLinkRequest(string Token);

/// <param name="Username">The linked Discord user, or null if this player has none.</param>
/// <param name="InviteUrl">Adds the bot to a Discord server; null while the bot is off.</param>
public record DiscordStatusDto(bool Enabled, string? Username, int AutopostServers, string? InviteUrl = null);

/// <summary>
/// Discord's interactions and webhook-events endpoints, and the "link Discord to this browser" flow. Everything here
/// answers 404 while the bot is disabled, except the status, which says it is off.
/// </summary>
[ApiController]
[Route("discord")]
[Produces("application/json")]
public class DiscordController(
    IOptionsMonitor<DiscordOptions> options,
    DiscordLinkTokens tokens,
    PlayerIdentity identity,
    GridDbContext db,
    TimeProvider timeProvider) : ControllerBase
{
    private bool Disabled => !options.CurrentValue.Enabled;

    /// <summary>
    /// Discord calls this for every slash command (signed with the application's key).
    /// </summary>
    [HttpPost("interactions")]
    [ApiExplorerSettings(IgnoreApi = true)]
    public async Task<IActionResult> Interactions([FromServices] DiscordInteractions interactions, CancellationToken ct)
    {
        if (Disabled)
            return NotFound();
        var body = await ReadVerifiedBody();
        if (body == null)
            return Unauthorized();

        var interaction = JsonNode.Parse(body);
        if (interaction == null)
            return BadRequest();

        return Content((await interactions.Handle(interaction, ct)).ToJsonString(), "application/json");
    }

    /// <summary>
    /// Discord's webhook events. When someone removes the app from their account, their link is removed.
    /// </summary>
    [HttpPost("events")]
    [ApiExplorerSettings(IgnoreApi = true)]
    public async Task<IActionResult> Events(CancellationToken ct)
    {
        if (Disabled)
            return NotFound();
        var body = await ReadVerifiedBody();
        if (body == null)
            return Unauthorized();

        var payload = JsonNode.Parse(body);
        if (payload?["type"]?.GetValue<int>() == 1 &&
            payload["event"]?["type"]?.GetValue<string>() == "APPLICATION_DEAUTHORIZED" &&
            ulong.TryParse(payload["event"]?["data"]?["user"]?["id"]?.GetValue<string>(), out var userId))
        {
            var link = await db.DiscordLinks.FirstOrDefaultAsync(l => l.DiscordUserId == userId, ct);
            if (link != null)
            {
                await db.DiscordAutoposts.Where(a => a.PlayerId == link.PlayerId).ExecuteDeleteAsync(ct);
                db.DiscordLinks.Remove(link);
                await db.SaveChangesAsync(ct);
            }
        }

        return NoContent();
    }

    /// <summary>
    /// What a link token is for, so the page can ask "link @name to this browser?".
    /// </summary>
    [HttpGet("link")]
    [EnableRateLimiting(RateLimits.Auth)]
    [ProducesResponseType<DiscordLinkPreviewDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<DiscordLinkPreviewDto>> PreviewLink([FromQuery] string token, CancellationToken ct)
    {
        if (Disabled)
            return NotFound();
        var claim = tokens.Read(token);
        if (claim == null)
            return Expired();

        var me = identity.CurrentPlayerId;
        var linked = me != null && await db.DiscordLinks.AnyAsync(l => l.DiscordUserId == claim.UserId && l.PlayerId == me, ct);
        return Ok(new DiscordLinkPreviewDto(claim.Username, claim.ExpiresAt, linked));
    }

    /// <summary>
    /// Links the Discord user in the token to this browser's player. Linking again from another browser moves the link,
    /// unless an account holds it (409).
    /// </summary>
    [HttpPost("link")]
    [EnableRateLimiting(RateLimits.Auth)]
    [ProducesResponseType<DiscordStatusDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<DiscordStatusDto>> Link(DiscordLinkRequest request, CancellationToken ct)
    {
        if (Disabled)
            return NotFound();
        var claim = tokens.Read(request.Token);
        if (claim == null)
            return Expired();

        var (playerId, _) = await identity.GetOrCreatePlayerId();

        // A link held by another account stays there: moving it would quietly take it from that account. Links of
        // anonymous players do move, so a player can carry their Discord link to a new browser.
        var heldByAccount = await db.DiscordLinks
            .Where(l => l.DiscordUserId == claim.UserId && l.PlayerId != playerId)
            .AnyAsync(l => db.Users.Any(u => u.Id == l.PlayerId), ct);
        if (heldByAccount)
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "This Discord user is already linked to another account.",
                Detail = "Sign in to that account, or unlink Discord there first."
            });

        // One Discord user per player and one player per Discord user.
        var previous = await db.DiscordLinks.Where(l => l.DiscordUserId == claim.UserId || l.PlayerId == playerId).ToListAsync(ct);
        var movedFrom = previous.Where(l => l.DiscordUserId == claim.UserId && l.PlayerId != playerId).Select(l => l.PlayerId).ToList();
        db.DiscordLinks.RemoveRange(previous);
        await db.SaveChangesAsync(ct);

        // Autopost choices belong to the Discord user, so they follow the link.
        if (movedFrom.Count > 0)
            await db.DiscordAutoposts.Where(a => movedFrom.Contains(a.PlayerId))
                .ExecuteUpdateAsync(a => a.SetProperty(x => x.PlayerId, playerId), ct);

        db.DiscordLinks.Add(new DbDiscordLink
        {
            DiscordUserId = claim.UserId,
            PlayerId = playerId,
            Username = claim.Username.Length > 64 ? claim.Username[..64] : claim.Username,
            LinkedAt = timeProvider.GetUtcNow()
        });
        await db.SaveChangesAsync(ct);

        return Ok(await StatusFor(playerId, ct));
    }

    /// <summary>
    /// Whether this browser's player is linked to Discord.
    /// </summary>
    [HttpGet("me")]
    [ProducesResponseType<DiscordStatusDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<DiscordStatusDto>> Status(CancellationToken ct)
    {
        if (!options.CurrentValue.Enabled)
            return Ok(new DiscordStatusDto(false, null, 0));
        return Ok(identity.CurrentPlayerId is { } id ? await StatusFor(id, ct) : new DiscordStatusDto(true, null, 0, InviteUrl));
    }

    /// <summary>
    /// Removes this player's Discord link and autopost settings.
    /// </summary>
    [HttpDelete("me")]
    [ProducesResponseType<DiscordStatusDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<DiscordStatusDto>> Unlink(CancellationToken ct)
    {
        if (Disabled)
            return NotFound();
        if (identity.CurrentPlayerId is { } id)
        {
            await db.DiscordAutoposts.Where(a => a.PlayerId == id).ExecuteDeleteAsync(ct);
            await db.DiscordLinks.Where(l => l.PlayerId == id).ExecuteDeleteAsync(ct);
        }

        return Ok(new DiscordStatusDto(true, null, 0, InviteUrl));
    }

    private async Task<DiscordStatusDto> StatusFor(Guid playerId, CancellationToken ct)
    {
        var link = await db.DiscordLinks.AsNoTracking().FirstOrDefaultAsync(l => l.PlayerId == playerId, ct);
        var servers = link == null ? 0 : await db.DiscordAutoposts.CountAsync(a => a.PlayerId == playerId, ct);
        return new DiscordStatusDto(true, link?.Username, servers, InviteUrl);
    }

    // View Channel, Send Messages, Embed Links and Attach Files: all the bot needs.
    internal const long BotPermissions = (1L << 10) | (1L << 11) | (1L << 14) | (1L << 15);

    private string? InviteUrl => string.IsNullOrEmpty(options.CurrentValue.ApplicationId)
        ? null
        : $"https://discord.com/oauth2/authorize?client_id={Uri.EscapeDataString(options.CurrentValue.ApplicationId)}" +
          $"&scope=bot+applications.commands&permissions={BotPermissions}";

    private BadRequestObjectResult Expired() => BadRequest(new ProblemDetails
    {
        Status = StatusCodes.Status400BadRequest,
        Title = "This link has expired or isn't valid.",
        Detail = "Run /animegrid link in Discord again to get a new one."
    });

    private async Task<byte[]?> ReadVerifiedBody()
    {
        using var buffer = new MemoryStream();
        await Request.Body.CopyToAsync(buffer);
        var body = buffer.ToArray();
        return DiscordSignature.IsValid(options.CurrentValue.PublicKey,
            Request.Headers[DiscordSignature.SignatureHeader], Request.Headers[DiscordSignature.TimestampHeader], body)
            ? body
            : null;
    }
}
