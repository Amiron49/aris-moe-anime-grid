using System.Text;
using System.Text.Json;
using Aris.Moe.Anime.Grid.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.Metrics;

/// <summary>
/// The live server dashboard: CPU, memory and IO as server-sent events, for admins.
/// </summary>
[ApiController]
[Route("admin/metrics")]
[Authorize(Policy = AdminKey.Policy)]
[ApiExplorerSettings(IgnoreApi = true)]
public class ServerMetricsController(ServerMetrics metrics, IOptions<JsonOptions> json) : ControllerBase
{
    /// <summary>
    /// A "history" event with the kept samples, then a "sample" event for each new one. The stream ends after a while
    /// (ServerMetrics:StreamDuration) and the browser's EventSource opens it again, so it's one request per stretch, not
    /// one per sample.
    /// </summary>
    [HttpGet("stream")]
    public async Task Stream(CancellationToken ct)
    {
        HttpContext.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();
        Response.ContentType = "text/event-stream";
        Response.Headers.CacheControl = "no-cache";
        // Stops nginx and similar proxies from holding the events back.
        Response.Headers["X-Accel-Buffering"] = "no";

        using var subscription = metrics.Subscribe();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        stop.CancelAfter(metrics.StreamDuration);

        try
        {
            await Write("retry: 5000\n\n", stop.Token);
            await Send("history", metrics.History(), stop.Token);
            await foreach (var sample in subscription.Reader.ReadAllAsync(stop.Token))
                await Send("sample", sample, stop.Token);
        }
        catch (OperationCanceledException)
        {
            // The browser went away, the server is stopping, or the stream has run its time.
        }
    }

    private Task Send<T>(string name, T data, CancellationToken ct) =>
        Write($"event: {name}\ndata: {JsonSerializer.Serialize(data, json.Value.JsonSerializerOptions)}\n\n", ct);

    private async Task Write(string text, CancellationToken ct)
    {
        await Response.Body.WriteAsync(Encoding.UTF8.GetBytes(text), ct);
        await Response.Body.FlushAsync(ct);
    }
}
