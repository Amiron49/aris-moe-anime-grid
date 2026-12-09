using System.Security.Claims;
using Aris.Moe.Anime.Grid.Auth;
using Aris.Moe.Anime.Grid.Dtos;
using Aris.Moe.Anime.Grid.Services;
using Microsoft.AspNetCore.Authentication;
using Aris.Moe.Anime.Grid.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Aris.Moe.Anime.Grid.Controllers;

/// <summary>
/// Signing in and out: passkeys, and AniList or MyAnimeList logins. Signing in on a device that has anonymous progress
/// merges that progress into the account.
/// </summary>
[ApiController]
[Route("auth")]
[EnableRateLimiting(RateLimits.Auth)]
[Produces("application/json")]
public class AuthController(
    AccountService accounts,
    AccountDtoFactory dtos,
    PlayerIdentity identity,
    ExternalLoginProviders providers) : ControllerBase
{
    /// <summary>
    /// WebAuthn options for creating a passkey (<c>PublicKeyCredentialCreationOptionsJSON</c>). Adds to the signed-in
    /// account, or creates an account for the current player, which needs a display name.
    /// </summary>
    [HttpPost("passkey/creation-options")]
    [ProducesResponseType<object>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CreationOptions(PasskeyCreationRequest request)
    {
        var current = identity.IsSignedIn ? await accounts.CurrentAccount() : null;
        var displayName = request.DisplayName;
        if (current == null)
        {
            var error = AccountService.ValidateDisplayName(displayName, out var normalized);
            if (error != null)
                return BadRequestWith(nameof(request.DisplayName), error);
            if (await accounts.IsDisplayNameTaken(normalized))
                return BadRequestWith(nameof(request.DisplayName), "That name is already taken.");
            displayName = normalized;
        }

        var json = await accounts.PasskeyCreationOptions(displayName ?? "Anime Grid player");
        return Content(json, "application/json");
    }

    /// <summary>
    /// Stores the passkey created with the options from <c>creation-options</c>, and signs in.
    /// </summary>
    [HttpPost("passkey/register")]
    [ProducesResponseType<AccountDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<AccountDto>> Register(PasskeyRegisterRequest request)
    {
        var (account, error) = await accounts.RegisterPasskey(request.Credential, request.DisplayName);
        if (account == null)
            return BadRequestWith(nameof(request.Credential), error ?? "The passkey could not be added.");
        return Ok(await dtos.For(account));
    }

    /// <summary>
    /// WebAuthn options for signing in with a passkey (<c>PublicKeyCredentialRequestOptionsJSON</c>).
    /// </summary>
    [HttpPost("passkey/request-options")]
    [ProducesResponseType<object>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RequestOptions()
    {
        return Content(await accounts.PasskeyRequestOptions(), "application/json");
    }

    /// <summary>
    /// Signs in with a passkey. Progress of an anonymous player on this device moves into the account.
    /// </summary>
    [HttpPost("passkey/login")]
    [ProducesResponseType<SignInResultDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<SignInResultDto>> Login(PasskeyLoginRequest request)
    {
        var (result, error) = await accounts.SignInWithPasskey(request.Credential);
        if (result == null)
            return BadRequestWith(nameof(request.Credential), error ?? "Sign-in failed.");

        var account = (await accounts.CurrentAccount())!;
        return Ok(new SignInResultDto(await dtos.For(account), result.Merged?.Moved ?? 0));
    }

    /// <summary>
    /// Starts an AniList or MyAnimeList login. The browser comes back to <c>/account</c>, or to the return URL.
    /// </summary>
    /// <param name="provider">AniList or MyAnimeList.</param>
    /// <param name="returnUrl">Where to go after the login, if it is a path on this site (such as the Discord link page).</param>
    [HttpGet("external/{provider}")]
    [ProducesResponseType(StatusCodes.Status302Found)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult External(string provider, [FromQuery] string? returnUrl = null)
    {
        if (!providers.Contains(provider))
            return NotFound();

        var properties = new AuthenticationProperties { RedirectUri = "/auth/external/complete" };
        properties.Items[ExternalLogins.ProviderItem] = provider;
        if (IsLocalPath(returnUrl))
            properties.Items[ExternalLogins.ReturnUrlItem] = returnUrl;
        return Challenge(properties, provider);
    }

    /// <summary>
    /// Where the OAuth handlers send the browser after a login: links or signs in, then redirects to <c>/account</c>.
    /// </summary>
    [HttpGet("external/complete")]
    [ApiExplorerSettings(IgnoreApi = true)]
    public async Task<IActionResult> ExternalComplete()
    {
        var result = await HttpContext.AuthenticateAsync(ExternalLogins.Scheme);
        await HttpContext.SignOutAsync(ExternalLogins.Scheme);

        string? provider = null;
        result.Properties?.Items.TryGetValue(ExternalLogins.ProviderItem, out provider);
        var subject = result.Principal?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (!result.Succeeded || provider == null || subject == null || !providers.Contains(provider))
            return Redirect("/account?error=" + Uri.EscapeDataString("The login failed. Try again."));

        var name = result.Principal!.FindFirst(ExternalLogins.NameClaim)?.Value;
        var (signedIn, error) = await accounts.CompleteExternalLogin(provider, subject, name);
        if (signedIn == null)
            return Redirect("/account?error=" + Uri.EscapeDataString(error ?? "The login failed."));

        if (result.Properties!.Items.TryGetValue(ExternalLogins.ReturnUrlItem, out var returnUrl) && IsLocalPath(returnUrl))
            return Redirect(returnUrl!);

        var merged = signedIn.Merged?.Moved ?? 0;
        return Redirect($"/account?signedIn={Uri.EscapeDataString(provider)}" + (merged > 0 ? $"&merged={merged}" : ""));
    }

    /// <summary>
    /// Signs out. The next visit starts a new anonymous player.
    /// </summary>
    [HttpPost("logout")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout()
    {
        await identity.SignOut();
        return NoContent();
    }

    /// <summary>
    /// A path on this site, so a crafted login link can't send someone elsewhere afterwards. Browsers drop tabs and line
    /// breaks from URLs ("/\t/evil.example" becomes "//evil.example"), so no control characters or spaces either.
    /// </summary>
    public static bool IsLocalPath(string? url) =>
        !string.IsNullOrEmpty(url) && url[0] == '/' && (url.Length == 1 || (url[1] != '/' && url[1] != '\\')) &&
        !url.Any(c => char.IsControl(c) || char.IsWhiteSpace(c));

    private BadRequestObjectResult BadRequestWith(string field, string error)
    {
        ModelState.AddModelError(field, error);
        return BadRequest(new ValidationProblemDetails(ModelState) { Detail = error });
    }
}
