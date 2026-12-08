using Aris.Moe.Anime.Grid.Auth;
using Aris.Moe.Anime.Grid.Core.Players;
using Aris.Moe.Anime.Grid.DataAccess.Models;
using Aris.Moe.Anime.Grid.Dtos;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;

namespace Aris.Moe.Anime.Grid.Services;

public class AccountDtoFactory(
    UserManager<DbAccount> users,
    IPlayerRepository players,
    ExternalLoginProviders providers,
    PlayerIdentity identity)
{
    public AccountDto Anonymous() => new(false, null, false, [], [], providers.Names.ToArray());

    public async Task<AccountDto> For(DbAccount account)
    {
        var player = await players.Get(account.Id);
        var passkeys = await users.GetPasskeysAsync(account);
        var logins = await users.GetLoginsAsync(account);
        return new AccountDto(
            true,
            player?.DisplayName,
            identity.IsAdmin,
            passkeys.OrderBy(p => p.CreatedAt)
                .Select(p => new PasskeyDto(WebEncoders.Base64UrlEncode(p.CredentialId), p.Name, p.CreatedAt))
                .ToArray(),
            logins.Select(l => l.LoginProvider).ToArray(),
            providers.Names.ToArray());
    }
}
