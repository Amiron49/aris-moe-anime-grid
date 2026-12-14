using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;

namespace Aris.Moe.Anime.Grid.Discord;

/// <summary>
/// A message to post. <see cref="AllowedMentions"/> is sent as Discord's <c>allowed_mentions</c>; by default nobody is
/// pinged.
/// </summary>
public record DiscordMessage(string Content, JsonObject? AllowedMentions = null, DiscordFile? File = null);

public record DiscordFile(string FileName, byte[] Content, string ContentType = "image/png");

/// <param name="RetryAfter">Set when Discord rate-limited the request.</param>
public record DiscordSendResult(HttpStatusCode Status, TimeSpan? RetryAfter = null, string? Error = null)
{
    public bool Success => (int)Status is >= 200 and < 300;

    /// <summary>
    /// The channel is gone or the bot may no longer post there.
    /// </summary>
    public bool ChannelUnreachable => Status is HttpStatusCode.Forbidden or HttpStatusCode.NotFound;
}

/// <summary>
/// The part of Discord's REST API the bot uses.
/// </summary>
public interface IDiscordRestClient
{
    Task<DiscordSendResult> CreateMessage(ulong channelId, DiscordMessage message, CancellationToken ct);

    /// <summary>
    /// Replaces all global slash commands of the application.
    /// </summary>
    Task<DiscordSendResult> OverwriteCommands(JsonArray commands, CancellationToken ct);

    /// <summary>
    /// The name of a server the bot is in, or a channel it can see; null if Discord won't say.
    /// </summary>
    Task<string?> Name(DiscordNameKind kind, ulong id, CancellationToken ct);
}

public enum DiscordNameKind
{
    Guild,
    Channel
}

public class DiscordRestClient(HttpClient http, IOptionsMonitor<DiscordOptions> options) : IDiscordRestClient
{
    public const string BaseAddress = "https://discord.com/api/v10/";

    public async Task<DiscordSendResult> CreateMessage(ulong channelId, DiscordMessage message, CancellationToken ct)
    {
        var payload = new JsonObject
        {
            ["content"] = message.Content,
            ["allowed_mentions"] = message.AllowedMentions?.DeepClone() ?? new JsonObject { ["parse"] = new JsonArray() }
        };

        HttpContent content;
        if (message.File == null)
        {
            content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json");
        }
        else
        {
            payload["attachments"] = new JsonArray(new JsonObject { ["id"] = 0, ["filename"] = message.File.FileName });
            var multipart = new MultipartFormDataContent
            {
                { new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json"), "payload_json" }
            };
            var file = new ByteArrayContent(message.File.Content);
            file.Headers.ContentType = new MediaTypeHeaderValue(message.File.ContentType);
            multipart.Add(file, "files[0]", message.File.FileName);
            content = multipart;
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, $"{BaseAddress}channels/{channelId}/messages") { Content = content };
        return await Send(request, ct);
    }

    public async Task<DiscordSendResult> OverwriteCommands(JsonArray commands, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put,
            $"{BaseAddress}applications/{options.CurrentValue.ApplicationId}/commands")
        {
            Content = new StringContent(commands.ToJsonString(), Encoding.UTF8, "application/json")
        };
        return await Send(request, ct);
    }

    public async Task<string?> Name(DiscordNameKind kind, ulong id, CancellationToken ct)
    {
        var path = kind == DiscordNameKind.Guild ? "guilds" : "channels";
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{BaseAddress}{path}/{id}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bot", options.CurrentValue.BotToken);
        try
        {
            using var response = await http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
                return null;
            return JsonNode.Parse(await response.Content.ReadAsStringAsync(ct))?["name"]?.GetValue<string>();
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    private async Task<DiscordSendResult> Send(HttpRequestMessage request, CancellationToken ct)
    {
        request.Headers.Authorization = new AuthenticationHeaderValue("Bot", options.CurrentValue.BotToken);
        try
        {
            using var response = await http.SendAsync(request, ct);
            if (response.IsSuccessStatusCode)
                return new DiscordSendResult(response.StatusCode);

            var body = await response.Content.ReadAsStringAsync(ct);
            TimeSpan? retryAfter = null;
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
                retryAfter = RetryAfter(body) ?? response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(5);

            return new DiscordSendResult(response.StatusCode, retryAfter, Truncate(body));
        }
        catch (HttpRequestException ex)
        {
            return new DiscordSendResult(HttpStatusCode.ServiceUnavailable, null, ex.Message);
        }
    }

    private static TimeSpan? RetryAfter(string body)
    {
        try
        {
            var seconds = JsonNode.Parse(body)?["retry_after"]?.GetValue<double>();
            return seconds == null ? null : TimeSpan.FromSeconds(Math.Max(0.5, seconds.Value));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string Truncate(string text) => text.Length <= 200 ? text : text[..200];
}

/// <summary>
/// Checks Discord's Ed25519 request signature: the signature covers the timestamp header followed by the raw body.
/// </summary>
public static class DiscordSignature
{
    public const string SignatureHeader = "X-Signature-Ed25519";
    public const string TimestampHeader = "X-Signature-Timestamp";

    public static bool IsValid(string publicKeyHex, string? signatureHex, string? timestamp, byte[] body)
    {
        if (string.IsNullOrEmpty(signatureHex) || string.IsNullOrEmpty(timestamp) || string.IsNullOrEmpty(publicKeyHex))
            return false;

        try
        {
            var publicKey = new Ed25519PublicKeyParameters(Convert.FromHexString(publicKeyHex));
            var signature = Convert.FromHexString(signatureHex);
            var message = Encoding.UTF8.GetBytes(timestamp).Concat(body).ToArray();

            var verifier = new Ed25519Signer();
            verifier.Init(false, publicKey);
            verifier.BlockUpdate(message, 0, message.Length);
            return verifier.VerifySignature(signature);
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException)
        {
            return false;
        }
    }
}
