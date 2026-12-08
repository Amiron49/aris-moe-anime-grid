using System.Net;
using System.Text.Json;
using Aris.Moe.Anime.Grid.Metrics;
using Microsoft.Extensions.Options;
using static Aris.Moe.Anime.Grid.Tests.AccountApiTests;

namespace Aris.Moe.Anime.Grid.Tests;

public class ServerMetricsTests
{
    /// <summary>
    /// A clock that only moves when told to.
    /// </summary>
    private sealed class ManualClock : TimeProvider
    {
        private long _ticks;
        private DateTimeOffset _now = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _ticks;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by)
        {
            _ticks += by.Ticks;
            _now += by;
        }
    }

    /// <summary>
    /// Linux's /proc and cgroup files, in a temporary folder.
    /// </summary>
    private sealed class FakeLinux : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), $"anime-grid-metrics-{Guid.NewGuid()}");
        public string Proc => Path.Combine(Root, "proc");
        public string Cgroup => Path.Combine(Root, "cgroup");

        public FakeLinux()
        {
            Directory.CreateDirectory(Path.Combine(Proc, "self"));
            Directory.CreateDirectory(Cgroup);
        }

        public void Write(string folder, string file, string text) => File.WriteAllText(Path.Combine(folder, file), text);

        public void Set(long hostBusy, long hostIdle, long cgroupCpuMicroseconds, long processRead, long processWrite,
            long containerRead, long containerWrite)
        {
            // user nice system idle iowait irq softirq steal guest guest_nice
            Write(Proc, "stat", $"cpu  {hostBusy} 0 0 {hostIdle} 0 0 0 0 0 0\ncpu0 1 2 3 4 5 6 7 8 0 0\nintr 1 2 3\n");
            Write(Proc, "meminfo", "MemTotal:        8000000 kB\nMemFree:         1000000 kB\nMemAvailable:    6000000 kB\n");
            Write(Proc, Path.Combine("self", "io"),
                $"rchar: 999999\nwchar: 999999\nsyscr: 10\nsyscw: 10\nread_bytes: {processRead}\nwrite_bytes: {processWrite}\ncancelled_write_bytes: 0\n");
            Write(Cgroup, "cpu.stat", $"usage_usec {cgroupCpuMicroseconds}\nuser_usec 1\nsystem_usec 1\n");
            Write(Cgroup, "cpu.max", "200000 100000\n");
            Write(Cgroup, "memory.current", "268435456\n");
            Write(Cgroup, "memory.max", "max\n");
            Write(Cgroup, "io.stat",
                $"8:0 rbytes={containerRead / 2} wbytes={containerWrite} rios=1 wios=1 dbytes=0 dios=0\n" +
                $"8:16 rbytes={containerRead / 2} wbytes=0 rios=1 wios=1 dbytes=0 dios=0\n");
        }

        public void Dispose()
        {
            try { Directory.Delete(Root, recursive: true); } catch (IOException) { }
        }
    }

    private static ServerMetrics Metrics(ServerMetricsOptions options, TimeProvider clock) =>
        new(Options.Create(options), clock);

    [Test]
    public async Task Sample_ReadsTheLinuxFiles_AndTurnsCountersIntoRates()
    {
        using var linux = new FakeLinux();
        var database = Path.Combine(linux.Root, "grid.db");
        File.WriteAllBytes(database, new byte[4096]);
        File.WriteAllBytes(database + "-wal", new byte[1024]);
        var clock = new ManualClock();
        var metrics = Metrics(new ServerMetricsOptions
        {
            ProcRoot = linux.Proc, CgroupRoot = linux.Cgroup, DatabaseFile = database, History = 2,
        }, clock);

        linux.Set(hostBusy: 1000, hostIdle: 3000, cgroupCpuMicroseconds: 0, processRead: 0, processWrite: 0,
            containerRead: 0, containerWrite: 0);
        var first = metrics.Sample();

        // Rates need two readings.
        await Assert.That(first.HostCpu).IsNull();
        await Assert.That(first.ContainerCpu).IsNull();
        await Assert.That(first.ProcessWriteBytesPerSecond).IsNull();
        // Sizes don't.
        await Assert.That(first.HostMemoryTotal).IsEqualTo(8_000_000L * 1024);
        await Assert.That(first.HostMemoryUsed).IsEqualTo(2_000_000L * 1024);
        await Assert.That(first.ContainerMemory).IsEqualTo(268_435_456L);
        await Assert.That(first.ContainerMemoryLimit).IsNull();
        await Assert.That(first.CpuLimitCores).IsEqualTo(2.0);
        await Assert.That(first.DatabaseBytes).IsEqualTo(4096L);
        await Assert.That(first.WalBytes).IsEqualTo(1024L);
        await Assert.That(first.DiskTotal ?? 0).IsGreaterThan(0L);

        clock.Advance(TimeSpan.FromSeconds(2));
        // 2 seconds: the host spent 25 of 100 jiffies busy, the container 1 core-second of 2 cores, and 4 MB were written.
        linux.Set(hostBusy: 1025, hostIdle: 3075, cgroupCpuMicroseconds: 1_000_000, processRead: 2048,
            processWrite: 4_000_000, containerRead: 1_000_000, containerWrite: 6_000_000);
        var second = metrics.Sample();

        await Assert.That(second.HostCpu).IsEqualTo(25.0);
        await Assert.That(second.ContainerCpu).IsEqualTo(25.0);
        await Assert.That(second.ProcessReadBytesPerSecond).IsEqualTo(1024.0);
        await Assert.That(second.ProcessWriteBytesPerSecond).IsEqualTo(2_000_000.0);
        await Assert.That(second.ContainerReadBytesPerSecond).IsEqualTo(500_000.0);
        await Assert.That(second.ContainerWriteBytesPerSecond).IsEqualTo(3_000_000.0);
        await Assert.That(second.UptimeSeconds).IsEqualTo(2.0);

        clock.Advance(TimeSpan.FromSeconds(2));
        metrics.Sample();
        // Only the last two are kept.
        await Assert.That(metrics.History().Select(s => s.UptimeSeconds)).IsEquivalentTo(new[] { 2.0, 4.0 });
    }

    [Test]
    public async Task Sample_WithoutLinuxFiles_LeavesThoseNumbersOut()
    {
        var clock = new ManualClock();
        var missing = Path.Combine(Path.GetTempPath(), $"anime-grid-missing-{Guid.NewGuid()}");
        var metrics = Metrics(new ServerMetricsOptions { ProcRoot = missing, CgroupRoot = missing }, clock);

        metrics.Sample();
        clock.Advance(TimeSpan.FromSeconds(2));
        var sample = metrics.Sample();

        await Assert.That(sample.HostCpu).IsNull();
        await Assert.That(sample.HostMemoryTotal).IsNull();
        await Assert.That(sample.ContainerCpu).IsNull();
        await Assert.That(sample.ContainerMemory).IsNull();
        await Assert.That(sample.ProcessWriteBytesPerSecond).IsNull();
        await Assert.That(sample.DatabaseBytes).IsNull();
        // The process's own numbers come from .NET and are always there.
        await Assert.That(sample.ProcessCpu).IsNotNull();
        await Assert.That(sample.ProcessMemory).IsGreaterThan(0L);
        await Assert.That(sample.Cores).IsGreaterThan(0);
    }

    [Test]
    public async Task Subscribers_GetNewSamples_UntilTheyLetGo()
    {
        var clock = new ManualClock();
        var metrics = Metrics(new ServerMetricsOptions(), clock);
        var subscription = metrics.Subscribe();

        metrics.Sample();
        await Assert.That(subscription.Reader.TryRead(out _)).IsTrue();

        subscription.Dispose();
        metrics.Sample();
        await Assert.That(subscription.Reader.TryRead(out _)).IsFalse();
    }

    [Test]
    public async Task Stream_IsForAdminsOnly()
    {
        await using var app = new TestApp();

        var anonymous = await app.CreateClient().GetAsync("/admin/metrics/stream");
        await Assert.That(anonymous.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);

        var player = Browser(app);
        await Register(player, new FakeAuthenticator(), "Mir");
        await Assert.That((await player.GetAsync("/admin/metrics/stream")).StatusCode).IsEqualTo(HttpStatusCode.Forbidden);
    }

    [Test]
    public async Task Stream_SendsTheHistory_ThenNewSamples()
    {
        await using var app = new TestApp(settings: new Dictionary<string, string>
        {
            ["ServerMetrics:Interval"] = "00:00:00.100",
        });
        var client = app.CreateClient();
        client.DefaultRequestHeaders.Add("X-Admin-Key", TestApp.AdminKey);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));

        using var response = await client.GetAsync("/admin/metrics/stream", HttpCompletionOption.ResponseHeadersRead,
            timeout.Token);
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(response.Content.Headers.ContentType?.MediaType).IsEqualTo("text/event-stream");

        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(timeout.Token));
        var events = new List<(string Name, JsonElement Data)>();
        string? name = null;
        while (events.Count < 2 && await reader.ReadLineAsync(timeout.Token) is { } line)
        {
            if (line.StartsWith("event: ")) name = line["event: ".Length..];
            else if (line.StartsWith("data: ")) events.Add((name!, JsonDocument.Parse(line["data: ".Length..]).RootElement));
        }

        await Assert.That(events[0].Name).IsEqualTo("history");
        await Assert.That(events[0].Data.ValueKind).IsEqualTo(JsonValueKind.Array);
        await Assert.That(events[1].Name).IsEqualTo("sample");
        await Assert.That(events[1].Data.GetProperty("processMemory").GetInt64()).IsGreaterThan(0L);
        await Assert.That(events[1].Data.TryGetProperty("cores", out _)).IsTrue();
    }
}
