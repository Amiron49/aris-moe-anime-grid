using Aris.Moe.Anime.Grid.Auth;
using Aris.Moe.Anime.Grid.Dtos;
using Aris.Moe.Anime.Grid.RateLimiting;
using Aris.Moe.Anime.Grid.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.Controllers;

/// <summary>
/// Instance numbers and player management, for admins (an admin account or the X-Admin-Key header).
/// </summary>
[ApiController]
[Route("admin")]
[Authorize(Policy = AdminKey.Policy)]
[Produces("application/json")]
public class AdminPlayersController(AdminService admin) : ControllerBase
{
    /// <summary>
    /// Totals for the whole instance, and how the last two weeks of daily grids were played.
    /// </summary>
    [HttpGet("stats")]
    [ProducesResponseType<AdminStatsDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<AdminStatsDto>> Stats(CancellationToken ct) => Ok(await admin.Stats(ct));

    /// <summary>
    /// Players, most recently seen first.
    /// </summary>
    /// <param name="q">Part of a display name, or a player ID.</param>
    /// <param name="filter">Accounts (default), Guests, Admins or All.</param>
    /// <param name="page">From 1.</param>
    /// <param name="pageSize">1 to 100, default 25.</param>
    [HttpGet("players")]
    [ProducesResponseType<AdminPlayerListDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<AdminPlayerListDto>> Players(string? q, AdminPlayerFilter? filter, int? page,
        int? pageSize, CancellationToken ct) =>
        Ok(await admin.Players(q, filter ?? AdminPlayerFilter.Accounts, page ?? 1, pageSize ?? 25, ct));

    [HttpGet("players/{id:guid}")]
    [ProducesResponseType<AdminPlayerDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AdminPlayerDto>> Player(Guid id, CancellationToken ct) =>
        await admin.Player(id, ct) is { } player ? Ok(player) : NotFound();

    /// <summary>
    /// Makes an account an admin, or takes it away. Only accounts can be admins, and admins can't demote themselves.
    /// </summary>
    [HttpPut("players/{id:guid}/admin")]
    [ProducesResponseType<AdminPlayerDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AdminPlayerDto>> SetAdmin(Guid id, AdminSetAdminRequest request, CancellationToken ct)
    {
        return await admin.SetAdmin(id, request.IsAdmin, ct) switch
        {
            AdminService.Outcome.NotFound => NotFound(),
            AdminService.Outcome.NeedsAccount => Problem("Only players with an account can be admins.", statusCode: 400),
            AdminService.Outcome.NotYourself => Problem("You can't remove your own admin role. Ask another admin.", statusCode: 409),
            _ => Ok(await admin.Player(id, ct))
        };
    }

    /// <summary>
    /// Deletes a player and everything stored about them: grids, guesses, account, passkeys, logins and Discord link.
    /// </summary>
    [HttpDelete("players/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        return await admin.Delete(id, ct) switch
        {
            AdminService.Outcome.NotFound => NotFound(),
            AdminService.Outcome.NotYourself => Problem("Delete your own account on the privacy page instead.", statusCode: 409),
            _ => NoContent()
        };
    }
}

/// <summary>
/// Becoming the first admin: a signed-in account that sends the configured admin key is made an admin.
/// </summary>
[ApiController]
[Route("admin/claim")]
[Produces("application/json")]
public class AdminClaimController(
    AdminService admin,
    PlayerIdentity identity,
    AccountService accounts,
    AccountDtoFactory dtos,
    IOptionsMonitor<AdminOptions> options) : ControllerBase
{
    /// <summary>
    /// Makes the signed-in account an admin if the X-Admin-Key header matches <c>Admin:ApiKey</c>.
    /// </summary>
    [HttpPost]
    [EnableRateLimiting(RateLimits.Auth)]
    [ProducesResponseType<AccountDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<AccountDto>> Claim(CancellationToken ct)
    {
        if (!AdminKey.Matches(options.CurrentValue.ApiKey, Request.Headers[AdminKey.HeaderName].ToString()))
            return Problem("That isn't the admin key.", statusCode: 403);
        if (!identity.IsSignedIn || identity.CurrentPlayerId is not { } id)
            return Problem("Sign in with your account first.", statusCode: 400);

        await admin.SetAdmin(id, true, ct);
        await identity.SignIn(id, true);
        var account = await accounts.CurrentAccount();
        return Ok(account == null ? await dtos.Anonymous() : await dtos.For(account));
    }
}
