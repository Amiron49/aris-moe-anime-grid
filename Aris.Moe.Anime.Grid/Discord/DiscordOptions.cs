namespace Aris.Moe.Anime.Grid.Discord;

public class DiscordOptions
{
    public const string SectionName = "Discord";

    /// <summary>
    /// While false the Discord endpoints answer 404 and nothing is queued or sent.
    /// </summary>
    public bool Enabled { get; set; }

    public string ApplicationId { get; set; } = string.Empty;

    /// <summary>
    /// The application's public key (hex), used to check that interactions really come from Discord.
    /// </summary>
    public string PublicKey { get; set; } = string.Empty;

    public string BotToken { get; set; } = string.Empty;

    /// <summary>
    /// The site's public address, used in links the bot posts.
    /// </summary>
    public string SiteUrl { get; set; } = "https://anime-grid.aris.moe";

    /// <summary>
    /// Registers the slash commands on startup.
    /// </summary>
    public bool RegisterCommands { get; set; } = true;

    /// <summary>
    /// Whether the background sender runs. Tests turn it off and send by hand.
    /// </summary>
    public bool BackgroundSending { get; set; } = true;

    public TimeSpan SendInterval { get; set; } = TimeSpan.FromSeconds(10);

    public int MaxAttempts { get; set; } = 5;

    /// <summary>
    /// After a restart, today's announcement is still sent if the rollover was at most this long ago.
    /// </summary>
    public TimeSpan AnnouncementCatchUp { get; set; } = TimeSpan.FromHours(1);

    public TimeSpan LinkTokenLifetime { get; set; } = TimeSpan.FromMinutes(10);
}
