using System.Diagnostics;
using System.Globalization;
using System.Threading.Channels;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.Metrics;

public class ServerMetricsOptions
{
    public const string SectionName = "ServerMetrics";

    /// <summary>
    /// Whether the server samples its CPU, memory and disk numbers for the admin dashboard.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// How often a sample is taken. Two seconds by default.
    /// </summary>
    public TimeSpan Interval { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>
    /// How many samples are kept, so a dashboard that opens has a few minutes of history at once.
    /// </summary>
    public int History { get; set; } = 150;

    /// <summary>
    /// How long one dashboard stream stays open. The browser reconnects on its own, which checks the admin role again.
    /// </summary>
    public TimeSpan StreamDuration { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Where Linux keeps process and host numbers. Tests point this at fake files.
    /// </summary>
    public string ProcRoot { get; set; } = "/proc";

    /// <summary>
    /// Where the container's cgroup v2 files are. Tests point this at fake files.
    /// </summary>
    public string CgroupRoot { get; set; } = "/sys/fs/cgroup";

    /// <summary>
    /// The SQLite database file, whose size and volume are reported. Empty when the database is in memory.
    /// </summary>
    public string? DatabaseFile { get; set; }

    /// <summary>
    /// The folder whose volume is reported when there is no database file.
    /// </summary>
    public string? DataDirectory { get; set; }
}

/// <summary>
/// One reading of the server. CPU is a percentage, memory and disk sizes are bytes, IO is bytes per second. Numbers that
/// need Linux files (the container, the host, IO) are null where those files aren't there, such as on Windows.
/// </summary>
public record ServerMetricsSample(
    DateTimeOffset Time,
    int Cores,
    double UptimeSeconds,
    double? ProcessCpu,
    long ProcessMemory,
    long GcHeap,
    int ThreadPoolThreads,
    double? ContainerCpu,
    double? CpuLimitCores,
    long? ContainerMemory,
    long? ContainerMemoryLimit,
    double? HostCpu,
    long? HostMemoryUsed,
    long? HostMemoryTotal,
    double? ProcessReadBytesPerSecond,
    double? ProcessWriteBytesPerSecond,
    double? ContainerReadBytesPerSecond,
    double? ContainerWriteBytesPerSecond,
    long? DiskFree,
    long? DiskTotal,
    long? DatabaseBytes,
    long? WalBytes);

/// <summary>
/// Takes samples of the server's CPU, memory and IO, keeps the latest ones and hands new ones to every open dashboard.
/// Rates (CPU, IO) compare two readings, so the first sample after start has none.
/// </summary>
public sealed class ServerMetrics(IOptions<ServerMetricsOptions> options, TimeProvider timeProvider)
{
    private readonly ServerMetricsOptions _options = options.Value;
    private readonly Lock _lock = new();
    private readonly Queue<ServerMetricsSample> _history = new();
    private readonly List<Channel<ServerMetricsSample>> _subscribers = [];
    private readonly DateTimeOffset _started = timeProvider.GetUtcNow();
    private Counters? _last;

    public TimeSpan Interval => _options.Interval;

    public TimeSpan StreamDuration => _options.StreamDuration;

    /// <summary>
    /// The kept samples, oldest first.
    /// </summary>
    public IReadOnlyList<ServerMetricsSample> History()
    {
        lock (_lock) return _history.ToArray();
    }

    /// <summary>
    /// New samples from now on, until the subscription is disposed. A slow reader loses the oldest samples, not the
    /// newest.
    /// </summary>
    public Subscription Subscribe()
    {
        var channel = Channel.CreateBounded<ServerMetricsSample>(new BoundedChannelOptions(8)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
        });
        lock (_lock) _subscribers.Add(channel);
        return new Subscription(channel.Reader, () =>
        {
            lock (_lock) _subscribers.Remove(channel);
            channel.Writer.TryComplete();
        });
    }

    public ServerMetricsSample Sample()
    {
        var counters = ReadCounters();
        var last = _last;
        _last = counters;
        var seconds = last is null ? 0 : timeProvider.GetElapsedTime(last.Timestamp, counters.Timestamp).TotalSeconds;
        double? Rate(double? now, double? before) =>
            seconds > 0 && now is { } n && before is { } b && n >= b ? (n - b) / seconds : null;

        var cores = Environment.ProcessorCount;
        var cpuLimit = ReadCpuLimit();
        var gc = GC.GetGCMemoryInfo();
        var (memoryUsed, memoryTotal) = ReadHostMemory();
        var (diskFree, diskTotal) = ReadDisk();
        var database = _options.DatabaseFile;

        var sample = new ServerMetricsSample(
            Time: timeProvider.GetUtcNow(),
            Cores: cores,
            UptimeSeconds: Math.Round((timeProvider.GetUtcNow() - _started).TotalSeconds),
            ProcessCpu: Percent(Rate(counters.ProcessCpuSeconds, last?.ProcessCpuSeconds), cores),
            ProcessMemory: Environment.WorkingSet,
            GcHeap: gc.HeapSizeBytes,
            ThreadPoolThreads: ThreadPool.ThreadCount,
            ContainerCpu: Percent(Rate(counters.ContainerCpuSeconds, last?.ContainerCpuSeconds), cpuLimit ?? cores),
            CpuLimitCores: cpuLimit,
            ContainerMemory: ReadLong(Path.Combine(_options.CgroupRoot, "memory.current")),
            ContainerMemoryLimit: ReadLong(Path.Combine(_options.CgroupRoot, "memory.max")),
            HostCpu: HostCpu(counters.HostCpu, last?.HostCpu),
            HostMemoryUsed: memoryUsed,
            HostMemoryTotal: memoryTotal,
            ProcessReadBytesPerSecond: Round(Rate(counters.ProcessRead, last?.ProcessRead)),
            ProcessWriteBytesPerSecond: Round(Rate(counters.ProcessWrite, last?.ProcessWrite)),
            ContainerReadBytesPerSecond: Round(Rate(counters.ContainerRead, last?.ContainerRead)),
            ContainerWriteBytesPerSecond: Round(Rate(counters.ContainerWrite, last?.ContainerWrite)),
            DiskFree: diskFree,
            DiskTotal: diskTotal,
            DatabaseBytes: string.IsNullOrEmpty(database) ? null : FileSize(database),
            WalBytes: string.IsNullOrEmpty(database) ? null : FileSize(database + "-wal"));

        lock (_lock)
        {
            _history.Enqueue(sample);
            while (_history.Count > Math.Max(1, _options.History))
                _history.Dequeue();
            foreach (var subscriber in _subscribers)
                subscriber.Writer.TryWrite(sample);
        }

        return sample;
    }

    private Counters ReadCounters()
    {
        var io = ReadKeyValues(Path.Combine(_options.ProcRoot, "self", "io"), ':');
        var cpuStat = ReadKeyValues(Path.Combine(_options.CgroupRoot, "cpu.stat"), ' ');
        var (containerRead, containerWrite) = ReadCgroupIo();
        return new Counters(
            timeProvider.GetTimestamp(),
            Environment.CpuUsage.TotalTime.TotalSeconds,
            cpuStat is not null && cpuStat.TryGetValue("usage_usec", out var usage) ? usage / 1_000_000.0 : null,
            ReadHostCpu(),
            io is not null && io.TryGetValue("read_bytes", out var read) ? read : null,
            io is not null && io.TryGetValue("write_bytes", out var written) ? written : null,
            containerRead,
            containerWrite);
    }

    /// <summary>
    /// Busy and total jiffies of all CPUs, from the first line of /proc/stat.
    /// </summary>
    private (double Busy, double Total)? ReadHostCpu()
    {
        var line = ReadLines(Path.Combine(_options.ProcRoot, "stat"))?.FirstOrDefault(l => l.StartsWith("cpu "));
        if (line is null) return null;
        var values = line.Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1)
            .Select(v => double.TryParse(v, CultureInfo.InvariantCulture, out var d) ? d : 0).ToArray();
        if (values.Length < 4) return null;
        // user nice system idle iowait irq softirq steal; guest time is already counted in user.
        var total = values.Take(8).Sum();
        var idle = values[3] + (values.Length > 4 ? values[4] : 0);
        return (total - idle, total);
    }

    private static double? HostCpu((double Busy, double Total)? now, (double Busy, double Total)? before)
    {
        if (now is not { } n || before is not { } b || n.Total <= b.Total) return null;
        return Math.Round(Math.Clamp((n.Busy - b.Busy) / (n.Total - b.Total) * 100, 0, 100), 1);
    }

    /// <summary>
    /// Bytes read and written by the whole container, summed over its devices, from the cgroup's io.stat.
    /// </summary>
    private (double? Read, double? Write) ReadCgroupIo()
    {
        var lines = ReadLines(Path.Combine(_options.CgroupRoot, "io.stat"));
        if (lines is null) return (null, null);
        double read = 0, write = 0;
        foreach (var line in lines)
        {
            foreach (var part in line.Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1))
            {
                var (key, value) = Split(part, '=');
                if (key == "rbytes") read += value ?? 0;
                else if (key == "wbytes") write += value ?? 0;
            }
        }

        return (read, write);
    }

    /// <summary>
    /// The container's CPU limit in cores, from cpu.max ("quota period", or "max" for none).
    /// </summary>
    private double? ReadCpuLimit()
    {
        var parts = ReadLines(Path.Combine(_options.CgroupRoot, "cpu.max"))?.FirstOrDefault()?.Split(' ');
        if (parts is not [var quota, var period]
            || !double.TryParse(quota, CultureInfo.InvariantCulture, out var q)
            || !double.TryParse(period, CultureInfo.InvariantCulture, out var p) || p <= 0)
            return null;
        return Math.Round(q / p, 2);
    }

    /// <summary>
    /// Used and total memory of the host, from /proc/meminfo. Used is total minus what's available, so the page cache
    /// doesn't count.
    /// </summary>
    private (long? Used, long? Total) ReadHostMemory()
    {
        var info = ReadKeyValues(Path.Combine(_options.ProcRoot, "meminfo"), ':');
        if (info is null || !info.TryGetValue("MemTotal", out var total) || !info.TryGetValue("MemAvailable", out var available))
            return (null, null);
        return ((long)(total - available) * 1024, (long)total * 1024);
    }

    private (long? Free, long? Total) ReadDisk()
    {
        try
        {
            var folder = string.IsNullOrEmpty(_options.DatabaseFile)
                ? _options.DataDirectory ?? AppContext.BaseDirectory
                : Path.GetDirectoryName(Path.GetFullPath(_options.DatabaseFile))!;
            var drive = new DriveInfo(Path.GetFullPath(folder));
            return drive.IsReady ? (drive.AvailableFreeSpace, drive.TotalSize) : (null, null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return (null, null);
        }
    }

    private static double? Percent(double? coresBusy, double cores) =>
        coresBusy is { } c && cores > 0 ? Math.Round(Math.Clamp(c / cores * 100, 0, 100), 1) : null;

    private static double? Round(double? value) => value is { } v ? Math.Round(v) : null;

    private static long? FileSize(string path)
    {
        try
        {
            var file = new FileInfo(path);
            return file.Exists ? file.Length : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static long? ReadLong(string path) =>
        ReadLines(path)?.FirstOrDefault() is { } line && long.TryParse(line.Trim(), CultureInfo.InvariantCulture, out var value)
            ? value
            : null;

    /// <summary>
    /// "key value" or "key: value kB" lines as numbers; null when the file isn't there.
    /// </summary>
    private static Dictionary<string, double>? ReadKeyValues(string path, char separator)
    {
        var lines = ReadLines(path);
        if (lines is null) return null;
        var values = new Dictionary<string, double>();
        foreach (var line in lines)
        {
            var (key, value) = Split(line, separator);
            if (value is { } v) values[key] = v;
        }

        return values;
    }

    private static (string Key, double? Value) Split(string text, char separator)
    {
        var at = text.IndexOf(separator);
        if (at <= 0) return (text, null);
        var number = text[(at + 1)..].Trim().Split(' ')[0];
        return (text[..at].Trim(), double.TryParse(number, CultureInfo.InvariantCulture, out var value) ? value : null);
    }

    private static string[]? ReadLines(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllLines(path) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private sealed record Counters(
        long Timestamp,
        double ProcessCpuSeconds,
        double? ContainerCpuSeconds,
        (double Busy, double Total)? HostCpu,
        double? ProcessRead,
        double? ProcessWrite,
        double? ContainerRead,
        double? ContainerWrite);

    public sealed class Subscription(ChannelReader<ServerMetricsSample> reader, Action dispose) : IDisposable
    {
        public ChannelReader<ServerMetricsSample> Reader { get; } = reader;

        public void Dispose() => dispose();
    }
}

/// <summary>
/// Takes a sample every interval while the server runs.
/// </summary>
public sealed class ServerMetricsSampler(ServerMetrics metrics, ILogger<ServerMetricsSampler> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(metrics.Interval);
        do
        {
            try
            {
                metrics.Sample();
            }
            catch (Exception e)
            {
                logger.LogWarning(e, "Couldn't sample the server metrics");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
    }
}
