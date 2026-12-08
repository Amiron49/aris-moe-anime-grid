using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.Discord;

public record DiscordLinkClaim(ulong UserId, string Username, DateTimeOffset ExpiresAt);

/// <summary>
/// Signed, short-lived tokens for the "link Discord" button. Nothing is stored until the player confirms the link.
/// </summary>
public class DiscordLinkTokens(IDataProtectionProvider dataProtection, IOptionsMonitor<DiscordOptions> options, TimeProvider timeProvider)
{
    private record Payload(ulong U, string N);

    private ITimeLimitedDataProtector Protector =>
        dataProtection.CreateProtector("Aris.Moe.Anime.Grid.DiscordLink").ToTimeLimitedDataProtector();

    public string Create(ulong userId, string username)
    {
        var expires = timeProvider.GetUtcNow() + options.CurrentValue.LinkTokenLifetime;
        return Protector.Protect(JsonSerializer.Serialize(new Payload(userId, username)), expires);
    }

    /// <summary>
    /// The Discord user in the token, or null if it is expired or was tampered with.
    /// </summary>
    public DiscordLinkClaim? Read(string? token)
    {
        if (string.IsNullOrEmpty(token))
            return null;

        try
        {
            var json = Protector.Unprotect(token, out var expiration);
            // The data protector checks against the real clock; also check the injected one so tests can move time.
            if (expiration <= timeProvider.GetUtcNow())
                return null;
            var payload = JsonSerializer.Deserialize<Payload>(json);
            return payload == null ? null : new DiscordLinkClaim(payload.U, payload.N, expiration);
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException or FormatException)
        {
            return null;
        }
    }
}
