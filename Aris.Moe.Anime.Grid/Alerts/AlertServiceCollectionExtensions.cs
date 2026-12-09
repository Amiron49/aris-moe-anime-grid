using Aris.Moe.Anime.Grid.Core.Alerts;

namespace Aris.Moe.Anime.Grid.Alerts;

public static class AlertServiceCollectionExtensions
{
    public const string WebhookEnvironmentVariable = "ALERT_DISCORD_WEBHOOK_URL";

    /// <summary>
    /// Alerts to a Discord webhook: failed data updates (raised where they happen), every logged error, the database
    /// size (see DatabaseSize) and Litestream replication problems.
    /// </summary>
    public static IServiceCollection AddGridAlerts(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<AlertOptions>().BindConfiguration(AlertOptions.SectionName)
            .PostConfigure(o =>
            {
                if (string.IsNullOrWhiteSpace(o.DiscordWebhookUrl))
                    o.DiscordWebhookUrl = configuration[WebhookEnvironmentVariable];
            });
        services.AddOptions<LitestreamOptions>().BindConfiguration(LitestreamOptions.SectionName);

        services.AddHttpClient(AlertSender.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(10));
        services.AddSingleton<DiscordAlerts>();
        services.AddSingleton<IAlerts>(sp => sp.GetRequiredService<DiscordAlerts>());
        services.AddHostedService<AlertSender>();
        services.AddHostedService<LitestreamMonitor>();
        services.AddSingleton<ILoggerProvider, AlertLoggerProvider>();
        return services;
    }
}
