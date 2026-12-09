using System.Net.Http.Json;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.Alerts;

/// <summary>
/// Posts queued alerts to the Discord webhook. A failed post is logged as a warning and dropped.
/// </summary>
public class AlertSender(
    DiscordAlerts alerts,
    IHttpClientFactory httpClients,
    IOptionsMonitor<AlertOptions> options,
    ILogger<AlertSender> logger) : BackgroundService
{
    public const string HttpClientName = "alerts";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var alert in alerts.Queue.ReadAllAsync(stoppingToken))
                await Send(alert, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    public async Task Send(Alert alert, CancellationToken ct)
    {
        if (options.CurrentValue.WebhookUri is not { } webhook)
            return;

        try
        {
            using var client = httpClients.CreateClient(HttpClientName);
            // No pings: the text never mentions anyone, and Discord is told not to resolve mentions either.
            using var response = await client.PostAsJsonAsync(webhook,
                new { content = alert.Text, allowed_mentions = new { parse = Array.Empty<string>() } }, ct);
            if (!response.IsSuccessStatusCode)
                logger.LogWarning("The alert webhook answered {Status} for a {Kind} alert.", (int)response.StatusCode, alert.Kind);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            // Warning, not error: an error would raise another alert.
            logger.LogWarning("Could not send a {Kind} alert: {Error}", alert.Kind, ex.GetType().Name);
        }
    }
}
