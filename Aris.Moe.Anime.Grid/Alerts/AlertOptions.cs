namespace Aris.Moe.Anime.Grid.Alerts;

public class AlertOptions
{
    public const string SectionName = "Alerts";

    /// <summary>
    /// A Discord channel webhook (Channel settings, Integrations, Webhooks). Empty: no alerts are sent. Also read from
    /// the <c>ALERT_DISCORD_WEBHOOK_URL</c> environment variable.
    /// </summary>
    public string? DiscordWebhookUrl { get; set; }

    /// <summary>
    /// After an alert, more of the same kind are held back this long (and counted in the next one).
    /// </summary>
    public TimeSpan Cooldown { get; set; } = TimeSpan.FromHours(1);

    public bool Enabled => WebhookUri != null;

    /// <summary>
    /// The webhook as an address, or null when it's missing or not an https URL.
    /// </summary>
    public Uri? WebhookUri =>
        Uri.TryCreate(DiscordWebhookUrl?.Trim(), UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? uri : null;
}
