using Aris.Moe.Anime.Grid.Core.Players;
using Aris.Moe.Anime.Grid.Dtos;
using Aris.Moe.Anime.Grid.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;

namespace Aris.Moe.Anime.Grid.Controllers;

/// <summary>
/// The current player's account: display name, passkeys and linked logins.
/// </summary>
[ApiController]
[Route("players/me/account")]
[Produces("application/json")]
public class AccountController(
    AccountService accounts,
    AccountDtoFactory dtos,
    PlayerIdentity identity,
    IPlayerRepository players) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<AccountDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<AccountDto>> Get()
    {
        var account = identity.IsSignedIn ? await accounts.CurrentAccount() : null;
        return Ok(account == null ? await dtos.Anonymous() : await dtos.For(account));
    }

    /// <summary>
    /// Changes the name shown on leaderboards. Only for signed-in players.
    /// </summary>
    [HttpPut("display-name")]
    [ProducesResponseType<AccountDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AccountDto>> SetDisplayName(DisplayNameRequest request)
    {
        var account = identity.IsSignedIn ? await accounts.CurrentAccount() : null;
        if (account == null)
            return Unauthorized();

        var error = await accounts.SetDisplayName(account.Id, request.DisplayName);
        if (error != null)
            return BadRequestWith(nameof(request.DisplayName), error);

        return Ok(await dtos.For(account));
    }

    /// <summary>
    /// Picks which anime titles to show: romaji, English or Japanese. Works for anonymous players too, and starts a
    /// player for a visitor without one. Only changes what is shown; title clues are judged on the main title.
    /// </summary>
    [HttpPut("title-language")]
    [ProducesResponseType<AccountDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<AccountDto>> SetTitleLanguage(TitleLanguageRequest request)
    {
        if (!Enum.IsDefined(request.TitleLanguage))
            return BadRequestWith(nameof(request.TitleLanguage), "Pick romaji, English or Japanese.");

        var (id, _) = await identity.GetOrCreatePlayerId();
        await players.SetTitleLanguage(id, request.TitleLanguage);
        return await Get();
    }

    /// <summary>
    /// Removes a passkey. The last way to sign in can't be removed.
    /// </summary>
    [HttpDelete("passkeys/{id}")]
    [ProducesResponseType<AccountDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AccountDto>> RemovePasskey(string id)
    {
        var account = identity.IsSignedIn ? await accounts.CurrentAccount() : null;
        if (account == null)
            return Unauthorized();

        byte[] credentialId;
        try { credentialId = WebEncoders.Base64UrlDecode(id); }
        catch (FormatException) { return BadRequestWith(nameof(id), "No such passkey."); }

        var error = await accounts.RemovePasskey(account, credentialId);
        return error != null ? BadRequestWith(nameof(id), error) : Ok(await dtos.For(account));
    }

    /// <summary>
    /// Unlinks AniList or MyAnimeList. The last way to sign in can't be removed.
    /// </summary>
    [HttpDelete("logins/{provider}")]
    [ProducesResponseType<AccountDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AccountDto>> RemoveLogin(string provider)
    {
        var account = identity.IsSignedIn ? await accounts.CurrentAccount() : null;
        if (account == null)
            return Unauthorized();

        var error = await accounts.RemoveLogin(account, provider);
        return error != null ? BadRequestWith(nameof(provider), error) : Ok(await dtos.For(account));
    }

    private BadRequestObjectResult BadRequestWith(string field, string error)
    {
        ModelState.AddModelError(field, error);
        return BadRequest(new ValidationProblemDetails(ModelState) { Detail = error });
    }
}
