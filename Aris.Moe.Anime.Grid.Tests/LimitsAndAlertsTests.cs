using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Aris.Moe.Anime.Grid.Alerts;
using Aris.Moe.Anime.Grid.Core;
using Aris.Moe.Anime.Grid.Core.Alerts;
using Aris.Moe.Anime.Grid.Core.Daily;
using Aris.Moe.Anime.Grid.Core.Grid;
using Aris.Moe.Anime.Grid.DataAccess.OfflineAnimeDb;
using Aris.Moe.Anime.Grid.Dtos;
using Aris.Moe.Anime.Grid.Services;
using FluentResults;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.Tests;

public class LimitsAndAlertsTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    private const string Proxy = "10.0.0.5";
    private const string Webhook = "https://discord.test/api/webhooks/123/not-a-real-token";

    private sealed class FromProxy : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                context.Connection.RemoteIpAddress = IPAddress.Parse(Proxy);
                return nextMiddleware(context);
            });
            next(app);
        };
    }

    /// <summary>
    /// Records what would have gone to Discord.
    /// </summary>
    private sealed class FakeDiscord : HttpMessageHandler
    {
        public ConcurrentQueue<string> Posts { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = await request.Content!.ReadFromJsonAsync<JsonElement>(ct);
            Posts.Enqueue(body.GetProperty("content").GetString()!);
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }

        public async Task<string[]> WaitFor(int count)
        {
            for (var i = 0; i < 100 && Posts.Count < count; i++)
                await Task.Delay(50);
            return Posts.ToArray();
        }
    }

    private sealed class RecordingAlerts : IAlerts
    {
        public ConcurrentQueue<(AlertKind Kind, string Message)> Raised { get; } = new();
        public void Raise(AlertKind kind, string message) => Raised.Enqueue((kind, message));
    }

    private class OptionsMonitorStub<T>(T value) : IOptionsMonitor<T>
    {
        public T CurrentValue => value;
        public T Get(string? name) => value;
        public IDisposable? OnChange(Action<T, string?> listener) => null;
    }

    private static TestApp App(Dictionary<string, string> settings, Action<IServiceCollection>? services = null)
    {
        settings["ReverseProxy:KnownProxies:0"] = Proxy;
        return new TestApp(settings: settings, services: s =>
        {
            s.AddSingleton<IStartupFilter, FromProxy>();
            services?.Invoke(s);
        });
    }

    private static TestApp AppWithDiscord(FakeDiscord discord, bool webhook = true) =>
        App(webhook ? new() { ["Alerts:DiscordWebhookUrl"] = Webhook } : new(),
            s => s.AddHttpClient(AlertSender.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => discord));

    private static HttpClient Client(TestApp app, string ip)
    {
        var client = app.CreateClient();
        client.DefaultRequestHeaders.Add("X-Forwarded-For", ip);
        return client;
    }

    [Test]
    public async Task NewPlayers_AreCappedPerAddressPerDay_ExistingOnesKeepPlaying()
    {
        await using var app = App(new() { ["Limits:NewPlayersPerIpPerDay"] = "2" });
        var first = Client(app, "203.0.113.7");
        var second = Client(app, "203.0.113.7");
        var third = Client(app, "203.0.113.7");
        var elsewhere = Client(app, "198.51.100.9");

        await Assert.That((await first.GetAsync("/DailyAnimeGrid")).StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That((await second.GetAsync("/DailyAnimeGrid")).StatusCode).IsEqualTo(HttpStatusCode.OK);
        var refused = await third.GetAsync("/DailyAnimeGrid");
        await Assert.That(refused.StatusCode).IsEqualTo(HttpStatusCode.TooManyRequests);
        await Assert.That(refused.Headers.RetryAfter).IsNotNull();
        await Assert.That(refused.Headers.Contains("Set-Cookie")).IsFalse();

        await Assert.That((await elsewhere.GetAsync("/DailyAnimeGrid")).StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That((await first.GetAsync("/DailyAnimeGrid")).StatusCode).IsEqualTo(HttpStatusCode.OK);
    }

    [Test]
    public async Task FullDatabase_RefusesNewPlayers_ButNotExistingOnes()
    {
        await using var app = App(new() { ["Limits:DatabaseMaxSizeMb"] = "100" });
        var existing = Client(app, "203.0.113.7");
        await existing.GetAsync("/DailyAnimeGrid");

        app.Services.GetRequiredService<DatabaseSize>().Update(150L * 1024 * 1024);

        var newcomer = Client(app, "198.51.100.9");
        await Assert.That((await newcomer.GetAsync("/DailyAnimeGrid")).StatusCode).IsEqualTo(HttpStatusCode.ServiceUnavailable);
        await Assert.That((await existing.GetAsync("/DailyAnimeGrid")).StatusCode).IsEqualTo(HttpStatusCode.OK);

        app.Services.GetRequiredService<DatabaseSize>().Update(50L * 1024 * 1024);
        await Assert.That((await newcomer.GetAsync("/DailyAnimeGrid")).StatusCode).IsEqualTo(HttpStatusCode.OK);
    }

    [Test]
    public async Task Guesses_StopAtTheCap_AndAreNotStored()
    {
        await using var app = App(new() { ["Limits:MaxGuessesPerGrid"] = "2" });
        var client = Client(app, "203.0.113.7");
        await client.GetAsync("/DailyAnimeGrid");

        int[] answers;
        using (var scope = app.Services.CreateScope())
        {
            var today = scope.ServiceProvider.GetRequiredService<IPuzzleClock>().Today;
            var grid = (await scope.ServiceProvider.GetRequiredService<IDailyPuzzleService>().GetForDate(today))!;
            var (column, row) = grid.GetByIndex(0)!.Value;
            answers = (await scope.ServiceProvider.GetRequiredService<IAnimeSearch>().Matches(column, row)).Select(a => a.Id).ToArray();
        }

        var wrong = Enumerable.Range(1, 600).Where(id => !answers.Contains(id)).Take(3).ToArray();
        SetCellResponse last = null!;
        foreach (var id in wrong)
        {
            var response = await client.PostAsJsonAsync("/DailyAnimeGrid/SetCell", new SetCellRequest(0, id, null), Json);
            last = (await response.Content.ReadFromJsonAsync<SetCellResponse>(Json))!;
        }

        await Assert.That(last.Counted).IsFalse();
        await Assert.That(last.ErrorMessage!).Contains("2 guesses");
        await Assert.That(last.Grid.GuessCount).IsEqualTo(2);

        // A right answer is refused too, but giving up still works.
        var right = await client.PostAsJsonAsync("/DailyAnimeGrid/SetCell", new SetCellRequest(0, answers[0], null), Json);
        await Assert.That((await right.Content.ReadFromJsonAsync<SetCellResponse>(Json))!.Success).IsFalse();
        var gaveUp = await client.PostAsJsonAsync("/DailyAnimeGrid/GiveUp", new GiveUpRequest(null), Json);
        await Assert.That((await gaveUp.Content.ReadFromJsonAsync<GridStateDto>(Json))!.IsFinished).IsTrue();
    }

    [Test]
    public async Task Alerts_GoToTheWebhook_OncePerKindPerCooldown()
    {
        var discord = new FakeDiscord();
        await using var app = AppWithDiscord(discord);
        _ = app.Server;
        var alerts = app.Services.GetRequiredService<IAlerts>();

        alerts.Raise(AlertKind.PopularityUpdateFailed, $"first, mentions {Webhook}");
        alerts.Raise(AlertKind.PopularityUpdateFailed, "second, held back");
        alerts.Raise(AlertKind.DatabaseSizeWarning, "another kind");

        var posts = await discord.WaitFor(2);
        await Task.Delay(200);
        await Assert.That(discord.Posts.Count).IsEqualTo(2);
        await Assert.That(posts[0]).Contains("AniList popularity update failed");
        await Assert.That(posts[0]).DoesNotContain("not-a-real-token");
        await Assert.That(posts.Any(p => p.Contains("another kind"))).IsTrue();
    }

    [Test]
    public async Task WithoutAWebhook_NothingIsSent()
    {
        var discord = new FakeDiscord();
        await using var app = AppWithDiscord(discord, webhook: false);
        _ = app.Server;
        app.Services.GetRequiredService<IAlerts>().Raise(AlertKind.Error, "nobody hears this");
        app.Services.GetRequiredService<ILogger<LimitsAndAlertsTests>>().LogError("neither this");

        await Task.Delay(300);
        await Assert.That(discord.Posts.Count).IsEqualTo(0);
    }

    [Test]
    public async Task LoggedErrors_Alert_WithTheTemplateButNotItsValues()
    {
        var discord = new FakeDiscord();
        await using var app = AppWithDiscord(discord);
        _ = app.Server;

        var player = Guid.NewGuid();
        app.Services.GetRequiredService<ILogger<LimitsAndAlertsTests>>()
            .LogError(new InvalidOperationException($"boom for {player}"), "Saving player {PlayerId} failed", player);

        var posts = await discord.WaitFor(1);
        await Assert.That(posts.Length).IsEqualTo(1);
        await Assert.That(posts[0]).Contains("Saving player {PlayerId} failed");
        await Assert.That(posts[0]).Contains("System.InvalidOperationException");
        await Assert.That(posts[0]).DoesNotContain(player.ToString());
        await Assert.That(posts[0]).DoesNotContain("boom");
    }

    /// <summary>
    /// A search that throws, like a bug in a controller would.
    /// </summary>
    private sealed class BrokenSearch : IAnimeSearch
    {
        public Task<Core.Anime.AnimeInfo[]> Find(string input, int max = 10) => throw new InvalidOperationException("kaboom");
        public Task<int> PossibleMatches(IAnimeRestriction restriction, params IAnimeRestriction[] restrictions) => throw new NotSupportedException();
        public Task<Core.Anime.AnimeInfo[]> Matches(IAnimeRestriction restriction, params IAnimeRestriction[] restrictions) => throw new NotSupportedException();
    }

    [Test]
    public async Task UnhandledRequestExceptions_Alert()
    {
        var discord = new FakeDiscord();
        await using var app = App(new() { ["Alerts:DiscordWebhookUrl"] = Webhook }, s =>
        {
            s.AddHttpClient(AlertSender.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => discord);
            s.AddSingleton<IAnimeSearch, BrokenSearch>();
        });

        var response = await Client(app, "203.0.113.7").GetAsync("/anime/search?q=test");
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.InternalServerError);

        var posts = await discord.WaitFor(1);
        await Assert.That(posts.Length).IsEqualTo(1);
        await Assert.That(posts[0]).Contains("System.InvalidOperationException");
        await Assert.That(posts[0]).DoesNotContain("kaboom");
    }

    [Test]
    public async Task RefusedNewPlayers_DoNotAlert()
    {
        var discord = new FakeDiscord();
        await using var app = App(new()
        {
            ["Alerts:DiscordWebhookUrl"] = Webhook,
            ["Limits:NewPlayersPerIpPerDay"] = "1"
        }, s => s.AddHttpClient(AlertSender.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => discord));

        await Client(app, "203.0.113.7").GetAsync("/DailyAnimeGrid");
        var refused = await Client(app, "203.0.113.7").GetAsync("/DailyAnimeGrid");
        await Assert.That(refused.StatusCode).IsEqualTo(HttpStatusCode.TooManyRequests);

        await Task.Delay(300);
        await Assert.That(discord.Posts.Count).IsEqualTo(0);
    }

    [Test]
    public async Task AlertGate_HoldsBackRepeats_AndCountsThem()
    {
        var gate = new AlertGate();
        var t = new DateTimeOffset(2026, 12, 9, 0, 0, 0, TimeSpan.Zero);
        var hour = TimeSpan.FromHours(1);

        await Assert.That(gate.TryPass(AlertKind.Error, t, hour, out _)).IsTrue();
        await Assert.That(gate.TryPass(AlertKind.Error, t.AddMinutes(10), hour, out _)).IsFalse();
        await Assert.That(gate.TryPass(AlertKind.Error, t.AddMinutes(20), hour, out _)).IsFalse();
        await Assert.That(gate.TryPass(AlertKind.ReplicationFailed, t.AddMinutes(20), hour, out _)).IsTrue();
        await Assert.That(gate.TryPass(AlertKind.Error, t.AddMinutes(61), hour, out var heldBack)).IsTrue();
        await Assert.That(heldBack).IsEqualTo(2);
    }

    [Test]
    public async Task DatabaseSize_AlertsAboveEachThreshold()
    {
        var alerts = new RecordingAlerts();
        var size = new DatabaseSize(
            new OptionsMonitorStub<LimitsOptions>(new LimitsOptions { DatabaseAlertSizeMb = 500, DatabaseMaxSizeMb = 1000 }),
            alerts);

        size.Update(400L * 1024 * 1024);
        size.Update(600L * 1024 * 1024);
        await Assert.That(size.IsFull).IsFalse();
        size.Update(1000L * 1024 * 1024);
        await Assert.That(size.IsFull).IsTrue();

        await Assert.That(alerts.Raised.Select(a => a.Kind).ToArray())
            .IsEquivalentTo(new[] { AlertKind.DatabaseSizeWarning, AlertKind.DatabaseFull });
    }

    [Test]
    public async Task FailedAnimeDatabaseUpdate_Alerts()
    {
        var alerts = new RecordingAlerts();
        var service = new OfflineAnimeDatabaseUpdateService(new FailingUpdater(),
            new OptionsMonitorStub<OfflineAnimeOptions>(new OfflineAnimeOptions { AutoUpdate = true, UpdateInterval = TimeSpan.FromDays(1) }),
            NullLogger<OfflineAnimeDatabaseUpdateService>.Instance, alerts);

        await service.StartAsync(CancellationToken.None);
        for (var i = 0; i < 50 && alerts.Raised.IsEmpty; i++)
            await Task.Delay(20);
        await service.StopAsync(CancellationToken.None);

        await Assert.That(alerts.Raised.Single().Kind).IsEqualTo(AlertKind.AnimeDatabaseUpdateFailed);
        await Assert.That(alerts.Raised.Single().Message).Contains("GitHub said no");
    }

    private sealed class FailingUpdater : IOfflineAnimeDatabaseUpdater
    {
        public Task<Result> Update(CancellationToken ct = default) => Task.FromResult(Result.Fail("GitHub said no"));
    }

    private const string Metrics = """
        # HELP litestream_sync_error_count Number of sync errors
        # TYPE litestream_sync_error_count counter
        litestream_sync_error_count{db="/app/data/anime-grid.db"} 0
        litestream_txid{db="/app/data/anime-grid.db"} 10
        litestream_disk_full{db="/app/data/anime-grid.db"} 0
        litestream_replica_operation_total{operation="PUT",replica_type="s3"} 5
        litestream_replica_operation_total{operation="GET",replica_type="s3"} 99
        litestream_replica_operation_errors_total{code="AccessDenied",operation="PUT",replica_type="s3"} 0
        """;

    private static string WithUploadErrors(int count) =>
        Metrics.Replace("code=\"AccessDenied\",operation=\"PUT\",replica_type=\"s3\"} 0",
            $"code=\"AccessDenied\",operation=\"PUT\",replica_type=\"s3\"}} {count}");

    [Test]
    public async Task Litestream_ParsesTheMetricsThatMatter()
    {
        var sample = LitestreamSample.Parse(WithUploadErrors(3));
        await Assert.That(sample.Txid).IsEqualTo(10);
        await Assert.That(sample.Uploads).IsEqualTo(5);
        await Assert.That(sample.SyncErrors).IsEqualTo(0);
        await Assert.That(sample.ReplicaErrors["PUT AccessDenied"]).IsEqualTo(3);
    }

    [Test]
    public async Task Litestream_ReportsNewErrorsOnce_AndAStalledReplica()
    {
        var watch = new LitestreamWatch(new LitestreamOptions { StalledAfter = TimeSpan.FromMinutes(10) });
        var t = new DateTimeOffset(2026, 12, 9, 0, 0, 0, TimeSpan.Zero);

        await Assert.That(watch.Check(LitestreamSample.Parse(Metrics), t)).IsEmpty();

        var failing = WithUploadErrors(2);
        var problems = watch.Check(LitestreamSample.Parse(failing), t.AddMinutes(1));
        await Assert.That(problems.Single()).Contains("PUT AccessDenied ×2");
        await Assert.That(watch.Check(LitestreamSample.Parse(failing), t.AddMinutes(2))).IsEmpty();

        // The database moves on, uploads don't.
        var changed = failing.Replace("anime-grid.db\"} 10", "anime-grid.db\"} 25");
        await Assert.That(watch.Check(LitestreamSample.Parse(changed), t.AddMinutes(3))).IsEmpty();
        await Assert.That(watch.Check(LitestreamSample.Parse(changed), t.AddMinutes(9))).IsEmpty();
        await Assert.That(watch.Check(LitestreamSample.Parse(changed), t.AddMinutes(13)).Single()).Contains("nothing has been uploaded");

        // An upload clears it.
        var uploaded = changed.Replace("operation=\"PUT\",replica_type=\"s3\"} 5", "operation=\"PUT\",replica_type=\"s3\"} 6");
        await Assert.That(watch.Check(LitestreamSample.Parse(uploaded), t.AddMinutes(14))).IsEmpty();
    }

    [Test]
    public async Task Litestream_UnreachableMetrics_AlertOnceAfterSeveralChecks()
    {
        var watch = new LitestreamWatch(new LitestreamOptions { UnreachableChecks = 3 });
        await Assert.That(watch.ReadFailed()).IsNull();
        await Assert.That(watch.ReadFailed()).IsNull();
        await Assert.That(watch.ReadFailed()).IsNotNull();
        await Assert.That(watch.ReadFailed()).IsNull();
    }
}
