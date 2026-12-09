using System.Globalization;
using Aris.Moe.Anime.Grid.Core.Alerts;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.Alerts;

public class LitestreamOptions
{
    public const string SectionName = "Litestream";

    /// <summary>
    /// Litestream's Prometheus endpoint. docker-entrypoint.sh sets it when Litestream runs; empty: nothing is watched.
    /// </summary>
    public string? MetricsUrl { get; set; }

    public TimeSpan CheckInterval { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>
    /// The database changed but nothing was uploaded for this long: replication is stuck.
    /// </summary>
    public TimeSpan StalledAfter { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>
    /// The metrics endpoint failed to answer this many checks in a row.
    /// </summary>
    public int UnreachableChecks { get; set; } = 3;
}

/// <summary>
/// The numbers from Litestream's metrics that tell whether replication works.
/// </summary>
public record LitestreamSample(
    double SyncErrors,
    double CheckpointErrors,
    double Txid,
    double Uploads,
    bool DiskFull,
    IReadOnlyDictionary<string, double> ReplicaErrors)
{
    public double TotalReplicaErrors => ReplicaErrors.Values.Sum();

    /// <summary>
    /// Reads the Prometheus text format. Counters are summed over all databases.
    /// </summary>
    public static LitestreamSample Parse(string text)
    {
        double sync = 0, checkpoint = 0, txid = 0, uploads = 0;
        var diskFull = false;
        var replicaErrors = new Dictionary<string, double>();

        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == '#')
                continue;

            var braceStart = line.IndexOf('{');
            var nameEnd = braceStart >= 0 ? braceStart : line.IndexOf(' ');
            if (nameEnd <= 0)
                continue;
            var name = line[..nameEnd];
            var labels = "";
            var rest = line[nameEnd..];
            if (braceStart >= 0)
            {
                var braceEnd = line.IndexOf('}', braceStart);
                if (braceEnd < 0)
                    continue;
                labels = line[(braceStart + 1)..braceEnd];
                rest = line[(braceEnd + 1)..];
            }

            var valueText = rest.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            if (!double.TryParse(valueText, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) || double.IsNaN(value))
                continue;

            switch (name)
            {
                case "litestream_sync_error_count":
                    sync += value;
                    break;
                case "litestream_checkpoint_error_count":
                    checkpoint += value;
                    break;
                case "litestream_txid":
                    txid += value;
                    break;
                case "litestream_disk_full":
                    diskFull |= value > 0;
                    break;
                case "litestream_replica_operation_total" when Label(labels, "operation") == "PUT":
                    uploads += value;
                    break;
                case "litestream_replica_operation_errors_total":
                    var key = $"{Label(labels, "operation") ?? "?"} {Label(labels, "code") ?? "?"}";
                    replicaErrors[key] = replicaErrors.GetValueOrDefault(key) + value;
                    break;
            }
        }

        return new LitestreamSample(sync, checkpoint, txid, uploads, diskFull, replicaErrors);
    }

    private static string? Label(string labels, string name)
    {
        var start = labels.IndexOf(name + "=\"", StringComparison.Ordinal);
        while (start > 0 && labels[start - 1] != ',' && labels[start - 1] != ' ')
            start = labels.IndexOf(name + "=\"", start + 1, StringComparison.Ordinal);
        if (start < 0)
            return null;
        start += name.Length + 2;
        var end = labels.IndexOf('"', start);
        return end < 0 ? null : labels[start..end];
    }
}

/// <summary>
/// Compares each sample with the one before and says what went wrong, if anything. Litestream's counters start at zero
/// with the container, so errors from before the first sample count too.
/// </summary>
public class LitestreamWatch(LitestreamOptions options)
{
    private LitestreamSample _previous = new(0, 0, 0, 0, false, new Dictionary<string, double>());
    private DateTimeOffset? _changedWithoutUploadSince;
    private int _failedReads;

    /// <summary>
    /// Problems in this sample, as lines for an alert. Empty when all is well.
    /// </summary>
    public IReadOnlyList<string> Check(LitestreamSample sample, DateTimeOffset now)
    {
        _failedReads = 0;
        var problems = new List<string>();

        var newReplicaErrors = sample.ReplicaErrors
            .Select(e => (e.Key, Count: e.Value - _previous.ReplicaErrors.GetValueOrDefault(e.Key)))
            .Where(e => e.Count > 0)
            .ToList();
        if (newReplicaErrors.Count > 0)
            problems.Add("Uploads to the replica failed: " +
                         string.Join(", ", newReplicaErrors.Select(e => $"{e.Key} ×{e.Count:0}")) + ".");
        if (sample.SyncErrors > _previous.SyncErrors)
            problems.Add($"{sample.SyncErrors - _previous.SyncErrors:0} sync error(s).");
        if (sample.CheckpointErrors > _previous.CheckpointErrors)
            problems.Add($"{sample.CheckpointErrors - _previous.CheckpointErrors:0} checkpoint error(s).");
        if (sample.DiskFull)
            problems.Add("The disk is full.");

        // A counter that went down means Litestream restarted; start over from this sample.
        var restarted = sample.Uploads < _previous.Uploads || sample.Txid < _previous.Txid;
        if (restarted || sample.Uploads > _previous.Uploads)
            _changedWithoutUploadSince = null;
        else if (sample.Txid > _previous.Txid)
            _changedWithoutUploadSince ??= now;

        if (_changedWithoutUploadSince is { } since && now - since >= options.StalledAfter)
            problems.Add($"The database changed {(now - since).TotalMinutes:0} minutes ago and nothing has been uploaded since.");

        _previous = sample;
        return problems;
    }

    /// <summary>
    /// Records a failed read of the metrics. Returns a problem once it has failed too often in a row.
    /// </summary>
    public string? ReadFailed()
    {
        _failedReads++;
        return _failedReads == options.UnreachableChecks
            ? $"Litestream's metrics haven't answered for {_failedReads} checks in a row; replication may have stopped."
            : null;
    }
}

/// <summary>
/// Reads Litestream's metrics every minute and raises a <see cref="AlertKind.ReplicationFailed"/> alert on errors,
/// a stalled replica or a metrics endpoint that stopped answering.
/// </summary>
public class LitestreamMonitor(
    IHttpClientFactory httpClients,
    IOptions<LitestreamOptions> options,
    IAlerts alerts,
    TimeProvider timeProvider,
    ILogger<LitestreamMonitor> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var o = options.Value;
        if (!Uri.TryCreate(o.MetricsUrl, UriKind.Absolute, out var url))
            return;

        var watch = new LitestreamWatch(o);
        using var timer = new PeriodicTimer(o.CheckInterval > TimeSpan.Zero ? o.CheckInterval : TimeSpan.FromMinutes(1), timeProvider);
        try
        {
            do
            {
                string? text = null;
                try
                {
                    using var client = httpClients.CreateClient(AlertSender.HttpClientName);
                    text = await client.GetStringAsync(url, stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
                {
                    logger.LogWarning("Could not read Litestream's metrics: {Error}", ex.GetType().Name);
                }

                List<string> lines = text == null
                    ? watch.ReadFailed() is { } failed ? [failed] : []
                    : watch.Check(LitestreamSample.Parse(text), timeProvider.GetUtcNow()).ToList();
                if (lines.Count > 0)
                {
                    logger.LogWarning("Litestream replication problem: {Problems}", string.Join(" ", lines));
                    alerts.Raise(AlertKind.ReplicationFailed, string.Join("\n", lines));
                }
            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }
}
