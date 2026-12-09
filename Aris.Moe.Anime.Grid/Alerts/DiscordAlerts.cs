using System.Threading.Channels;
using Aris.Moe.Anime.Grid.Core.Alerts;
using Aris.Moe.Anime.Grid.Services;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.Alerts;

public record Alert(AlertKind Kind, string Text, DateTimeOffset At);

/// <summary>
/// Queues alerts for <see cref="AlertSender"/>, one per kind per cooldown. Does nothing without a webhook URL.
/// </summary>
public class DiscordAlerts(IOptionsMonitor<AlertOptions> options, TimeProvider timeProvider) : IAlerts
{
    /// <summary>
    /// Discord cuts messages at 2000 characters.
    /// </summary>
    public const int MaxLength = 1800;

    private readonly AlertGate _gate = new();

    private readonly Channel<Alert> _queue = Channel.CreateBounded<Alert>(
        new BoundedChannelOptions(50) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });

    public ChannelReader<Alert> Queue => _queue.Reader;

    public void Raise(AlertKind kind, string message)
    {
        try
        {
            var o = options.CurrentValue;
            if (!o.Enabled)
                return;

            var now = timeProvider.GetUtcNow();
            if (!_gate.TryPass(kind, now, o.Cooldown, out var heldBack))
                return;

            var text = Format(kind, message, o.DiscordWebhookUrl);
            if (heldBack > 0)
                text += $"\n_{heldBack} more like this since the last one._";
            _queue.Writer.TryWrite(new Alert(kind, text, now));
        }
        catch
        {
            // Alerting must never break what raised the alert.
        }
    }

    public static string Title(AlertKind kind) => kind switch
    {
        AlertKind.AnimeDatabaseUpdateFailed => "Anime database update failed",
        AlertKind.AnimeDatabaseStale => "Anime database source looks abandoned",
        AlertKind.PopularityUpdateFailed => "AniList popularity update failed",
        AlertKind.ReplicationFailed => "Database backup (Litestream) problem",
        AlertKind.Error => "Error",
        AlertKind.DatabaseSizeWarning => "Database is getting big",
        AlertKind.DatabaseFull => "Database size limit reached",
        _ => kind.ToString()
    };

    private static string Format(AlertKind kind, string message, string? webhookUrl)
    {
        // The webhook URL is a secret; make sure no message ever repeats it.
        if (!string.IsNullOrEmpty(webhookUrl))
            message = message.Replace(webhookUrl.Trim(), "(webhook)", StringComparison.OrdinalIgnoreCase);
        var text = $"**{Title(kind)}** · Anime Grid {AppVersion.Current}\n{message.Trim()}";
        return text.Length <= MaxLength ? text : text[..(MaxLength - 1)] + "…";
    }
}
