using System.Text.RegularExpressions;
using Aris.Moe.Anime.Grid.Core.Players;
using Aris.Moe.Anime.Grid.DataAccess.Models;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;

namespace Aris.Moe.Anime.Grid.Services;

/// <summary>
/// Accounts on top of anonymous players. Creating an account keeps the player's ID, so nothing has to move. Signing in
/// to an existing account merges the anonymous player of this device into it.
/// </summary>
public partial class AccountService(
    UserManager<DbAccount> users,
    IPasskeyHandler<DbAccount> passkeys,
    IPlayerRepository players,
    PlayerIdentity identity,
    IHttpContextAccessor accessor,
    IDataProtectionProvider dataProtection,
    TimeProvider timeProvider,
    ILogger<AccountService> logger)
{
    private const string CeremonyCookie = "ag_passkey";
    private static readonly TimeSpan CeremonyLifetime = TimeSpan.FromMinutes(5);

    public const int DisplayNameMinLength = 3;
    public const int DisplayNameMaxLength = 24;

    private HttpContext Context => accessor.HttpContext ?? throw new InvalidOperationException("No HTTP request.");

    private ITimeLimitedDataProtector Protector =>
        dataProtection.CreateProtector("Aris.Moe.Anime.Grid.Passkey").ToTimeLimitedDataProtector();

    public record SignInResult(Guid AccountId, MergeResult? Merged);

    public async Task<DbAccount?> CurrentAccount() =>
        identity.CurrentPlayerId is { } id ? await users.FindByIdAsync(id.ToString()) : null;

    // ---------------------------------------------------------------- passkeys

    /// <summary>
    /// Options for <c>navigator.credentials.create()</c>, to add a passkey to the current player.
    /// </summary>
    public async Task<string> PasskeyCreationOptions(string displayName)
    {
        var (playerId, _) = await identity.GetOrCreatePlayerId();
        var account = await users.FindByIdAsync(playerId.ToString());
        var user = new PasskeyUserEntity
        {
            Id = playerId.ToString(),
            Name = account?.UserName ?? displayName,
            DisplayName = displayName
        };

        var result = await passkeys.MakeCreationOptionsAsync(user, Context);
        StoreCeremony("create", result.AttestationState);
        return result.CreationOptionsJson;
    }

    /// <summary>
    /// Verifies a new passkey and stores it, creating the account first if the player had none.
    /// </summary>
    public async Task<(DbAccount? Account, string? Error)> RegisterPasskey(string credentialJson, string? displayName)
    {
        if (identity.CurrentPlayerId is not { } playerId)
            return (null, "Start the passkey setup again.");

        var state = TakeCeremony("create");
        if (state == null)
            return (null, "The passkey setup timed out. Try again.");

        var attestation = await passkeys.PerformAttestationAsync(new PasskeyAttestationContext
        {
            CredentialJson = credentialJson,
            AttestationState = state,
            HttpContext = Context
        });
        if (!attestation.Succeeded)
        {
            logger.LogInformation("Passkey registration failed: {Error}", attestation.Failure.Message);
            return (null, "The passkey could not be verified.");
        }

        if (attestation.UserEntity.Id != playerId.ToString())
            return (null, "Start the passkey setup again.");

        var (account, error) = await GetOrCreateAccount(playerId, displayName);
        if (account == null)
            return (null, error);

        var passkey = attestation.Passkey;
        passkey.Name ??= DefaultPasskeyName();
        var stored = await users.AddOrUpdatePasskeyAsync(account, passkey);
        if (!stored.Succeeded)
            return (null, string.Join(" ", stored.Errors.Select(e => e.Description)));

        await SignIn(account);
        return (account, null);
    }

    /// <summary>
    /// Options for <c>navigator.credentials.get()</c>. Passkeys are discoverable, so no user is needed.
    /// </summary>
    public async Task<string> PasskeyRequestOptions()
    {
        var result = await passkeys.MakeRequestOptionsAsync(null, Context);
        StoreCeremony("get", result.AssertionState);
        return result.RequestOptionsJson;
    }

    /// <summary>
    /// Verifies a passkey assertion and signs in to its account.
    /// </summary>
    public async Task<(SignInResult? Result, string? Error)> SignInWithPasskey(string credentialJson)
    {
        var state = TakeCeremony("get");
        if (state == null)
            return (null, "The sign-in timed out. Try again.");

        var assertion = await passkeys.PerformAssertionAsync(new PasskeyAssertionContext
        {
            CredentialJson = credentialJson,
            AssertionState = state,
            HttpContext = Context
        });
        if (!assertion.Succeeded)
        {
            logger.LogInformation("Passkey sign-in failed: {Error}", assertion.Failure.Message);
            return (null, "That passkey isn't known here. Create an account first.");
        }

        // Saves the new signature counter and last-used details.
        await users.AddOrUpdatePasskeyAsync(assertion.User, assertion.Passkey);
        return (await SignInAndMerge(assertion.User), null);
    }

    public async Task<string?> RemovePasskey(DbAccount account, byte[] credentialId)
    {
        var all = await users.GetPasskeysAsync(account);
        if (all.All(p => !p.CredentialId.AsSpan().SequenceEqual(credentialId)))
            return "No such passkey.";

        var logins = await users.GetLoginsAsync(account);
        if (all.Count + logins.Count <= 1)
            return "This is your only way to sign in. Add another passkey or login first.";

        var result = await users.RemovePasskeyAsync(account, credentialId);
        return result.Succeeded ? null : string.Join(" ", result.Errors.Select(e => e.Description));
    }

    // ---------------------------------------------------------------- external logins

    /// <summary>
    /// Finishes an AniList or MyAnimeList login: signs in to the account it belongs to, links it to the account that is
    /// signed in, or creates an account for the current player. A login of another account is not linked.
    /// </summary>
    public async Task<(SignInResult? Result, string? Error)> CompleteExternalLogin(string provider, string subject, string? name)
    {
        var owner = await users.FindByLoginAsync(provider, subject);
        var current = identity.IsSignedIn ? await CurrentAccount() : null;
        if (owner != null)
        {
            // Linking a login that belongs to someone else's account would quietly switch accounts; refuse instead.
            if (current != null && current.Id != owner.Id)
                return (null, $"This {provider} login is already linked to another account. Sign out and sign in with " +
                              $"{provider} to use that account, or unlink it there first.");
            return (await SignInAndMerge(owner), null);
        }

        if (current == null)
        {
            var (playerId, _) = await identity.GetOrCreatePlayerId();
            var (created, error) = await GetOrCreateAccount(playerId, await FreeDisplayName(name, playerId));
            if (created == null)
                return (null, error);
            current = created;
        }

        var added = await users.AddLoginAsync(current, new UserLoginInfo(provider, subject, provider));
        if (!added.Succeeded)
            return (null, string.Join(" ", added.Errors.Select(e => e.Description)));

        await SignIn(current);
        return (new SignInResult(current.Id, null), null);
    }

    public async Task<string?> RemoveLogin(DbAccount account, string provider)
    {
        var logins = await users.GetLoginsAsync(account);
        var login = logins.FirstOrDefault(l => l.LoginProvider == provider);
        if (login == null)
            return "No such login.";

        var passkeyCount = (await users.GetPasskeysAsync(account)).Count;
        if (passkeyCount + logins.Count <= 1)
            return "This is your only way to sign in. Add a passkey first.";

        var result = await users.RemoveLoginAsync(account, login.LoginProvider, login.ProviderKey);
        return result.Succeeded ? null : string.Join(" ", result.Errors.Select(e => e.Description));
    }

    // ---------------------------------------------------------------- display names

    /// <summary>
    /// Trims and checks a display name. Returns an error message, or null if it can be used.
    /// </summary>
    public static string? ValidateDisplayName(string? displayName, out string normalized)
    {
        normalized = Regex.Replace(displayName?.Trim() ?? "", @"\s+", " ");
        if (normalized.Length < DisplayNameMinLength || normalized.Length > DisplayNameMaxLength)
            return $"Display names are {DisplayNameMinLength} to {DisplayNameMaxLength} characters long.";
        if (!DisplayNamePattern().IsMatch(normalized))
            return "Use letters, numbers, spaces and . _ - only.";
        return null;
    }

    public Task<bool> IsDisplayNameTaken(string displayName) =>
        players.IsDisplayNameTaken(displayName, identity.CurrentPlayerId ?? Guid.Empty);

    public async Task<string?> SetDisplayName(Guid playerId, string? displayName)
    {
        var error = ValidateDisplayName(displayName, out var name);
        if (error != null)
            return error;
        if (await players.IsDisplayNameTaken(name, playerId))
            return "That name is already taken.";

        await players.SetDisplayName(playerId, name);
        return null;
    }

    // ---------------------------------------------------------------- helpers

    private async Task<(DbAccount? Account, string? Error)> GetOrCreateAccount(Guid playerId, string? displayName)
    {
        var existing = await users.FindByIdAsync(playerId.ToString());
        if (existing != null)
            return (existing, null);

        var error = ValidateDisplayName(displayName, out var name);
        if (error != null)
            return (null, error);
        if (await players.IsDisplayNameTaken(name, playerId))
            return (null, "That name is already taken.");

        var account = new DbAccount
        {
            Id = playerId,
            UserName = playerId.ToString("N"),
            CreatedAt = timeProvider.GetUtcNow()
        };
        var created = await users.CreateAsync(account);
        if (!created.Succeeded)
            return (null, string.Join(" ", created.Errors.Select(e => e.Description)));

        await players.SetDisplayName(playerId, name);
        return (account, null);
    }

    /// <summary>
    /// A display name based on the provider's user name, with a number added if it is taken.
    /// </summary>
    private async Task<string> FreeDisplayName(string? wanted, Guid playerId)
    {
        var cleaned = Regex.Replace(wanted ?? "", @"[^\p{L}\p{N} ._-]", "").Trim();
        if (cleaned.Length < DisplayNameMinLength)
            cleaned = "Player";
        if (cleaned.Length > DisplayNameMaxLength - 5)
            cleaned = cleaned[..(DisplayNameMaxLength - 5)];

        var candidate = cleaned;
        for (var i = 2; await players.IsDisplayNameTaken(candidate, playerId); i++)
            candidate = $"{cleaned} {i}";
        return candidate;
    }

    private async Task<SignInResult> SignInAndMerge(DbAccount account)
    {
        MergeResult? merged = null;
        if (identity.CurrentPlayerId is { } current && current != account.Id && !identity.IsSignedIn)
        {
            merged = await players.Merge(current, account.Id);
            identity.ForgetTouch(current);
            logger.LogInformation("Merged anonymous player {From} into account {Into}: {Result}", current, account.Id, merged);
        }

        await SignIn(account);
        return new SignInResult(account.Id, merged);
    }

    private async Task SignIn(DbAccount account)
    {
        var player = await players.Get(account.Id);
        await identity.SignIn(account.Id, player?.IsAdmin == true);
    }

    private string DefaultPasskeyName() => $"Passkey from {timeProvider.GetUtcNow():yyyy-MM-dd}";

    private void StoreCeremony(string kind, string? state)
    {
        var protectedState = Protector.Protect($"{kind}:{state}", CeremonyLifetime);
        Context.Response.Cookies.Append(CeremonyCookie, protectedState, new CookieOptions
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Strict,
            Secure = Context.Request.IsHttps,
            MaxAge = CeremonyLifetime
        });
    }

    private string? TakeCeremony(string kind)
    {
        if (!Context.Request.Cookies.TryGetValue(CeremonyCookie, out var value))
            return null;

        Context.Response.Cookies.Delete(CeremonyCookie);
        try
        {
            var state = Protector.Unprotect(value);
            return state.StartsWith(kind + ":") ? state[(kind.Length + 1)..] : null;
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            return null;
        }
    }

    [GeneratedRegex(@"^[\p{L}\p{N}][\p{L}\p{N} ._-]*$")]
    private static partial Regex DisplayNamePattern();
}
