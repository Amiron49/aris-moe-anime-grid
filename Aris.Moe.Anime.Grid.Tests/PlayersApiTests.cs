using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Aris.Moe.Anime.Grid.DataAccess;
using Aris.Moe.Anime.Grid.Dtos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Aris.Moe.Anime.Grid.DataAccess.Sqlite;
using Aris.Moe.Anime.Grid.Services;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.Tests;

public class PlayersApiTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private static async Task<GridStateDto> PlayAndGiveUp(HttpClient client)
    {
        await client.GetAsync("/DailyAnimeGrid");
        var response = await client.PostAsJsonAsync("/DailyAnimeGrid/GiveUp", new GiveUpRequest(null), Json);
        return (await response.Content.ReadFromJsonAsync<GridStateDto>(Json))!;
    }

    private static async Task<int> PlayerCount(TestApp app)
    {
        using var scope = app.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<GridDbContext>().Players.CountAsync();
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task CookieKeys_AreStoredInTheDatabase_UnlessItIsInMemory(bool inDatabase)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<GridDbContext, SqliteGridDbContext>(o => o.UseSqliteFile("Data Source=unused.db"));
        services.AddCookieKeys(inDatabase);
        await using var provider = services.BuildServiceProvider();

        var repository = provider.GetRequiredService<IOptions<KeyManagementOptions>>().Value.XmlRepository;
        await Assert.That(repository is EntityFrameworkCoreXmlRepository<GridDbContext>).IsEqualTo(inDatabase);
    }

    [Test]
    public async Task FirstVisit_CreatesThePlayerRow()
    {
        await using var app = new TestApp();
        var client = app.CreateClient();

        await Assert.That(await PlayerCount(app)).IsEqualTo(0);
        await client.GetAsync("/DailyAnimeGrid");
        await client.GetAsync("/DailyAnimeGrid");
        await Assert.That(await PlayerCount(app)).IsEqualTo(1);
    }

    [Test]
    public async Task Stats_CountFinishedGridsAndStreak()
    {
        await using var app = new TestApp();
        var client = app.CreateClient();

        var empty = await client.GetFromJsonAsync<PlayerStatsDto>("/players/me/stats", Json);
        await Assert.That(empty!.Played).IsEqualTo(0);

        await PlayAndGiveUp(client);
        var stats = await client.GetFromJsonAsync<PlayerStatsDto>("/players/me/stats", Json);

        await Assert.That(stats!.Played).IsEqualTo(1);
        await Assert.That(stats.Finished).IsEqualTo(1);
        await Assert.That(stats.CurrentStreak).IsEqualTo(1);
        await Assert.That(stats.BestStreak).IsEqualTo(1);
        await Assert.That(stats.TierCounts.Common + stats.TierCounts.Uncommon + stats.TierCounts.Rare + stats.TierCounts.VeryRare).IsEqualTo(0);
    }

    [Test]
    public async Task Archive_ShowsTodayWithThePlayersStatus()
    {
        await using var app = new TestApp();
        var client = app.CreateClient();

        var before = await client.GetFromJsonAsync<ArchiveDto>("/DailyAnimeGrid/Archive", Json);
        var today = before!.To;
        await Assert.That(before.Entries.Single(e => e.Date == today).Status).IsEqualTo(ArchiveStatus.NotStarted);
        await Assert.That(before.Entries.All(e => e.Date <= today)).IsTrue();

        await PlayAndGiveUp(client);
        var after = await client.GetFromJsonAsync<ArchiveDto>("/DailyAnimeGrid/Archive", Json);
        var entry = after!.Entries.Single(e => e.Date == today);
        await Assert.That(entry.Status).IsEqualTo(ArchiveStatus.Finished);
        await Assert.That(entry.GaveUp).IsTrue();
        await Assert.That(entry.MaxScore).IsEqualTo(675);

        var bad = await client.GetAsync($"/DailyAnimeGrid/Archive?from={today:yyyy-MM-dd}&to={today.AddDays(-1):yyyy-MM-dd}");
        await Assert.That(bad.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
    }

    [Test]
    public async Task Export_IsADownloadWithTheGrids()
    {
        await using var app = new TestApp();
        var client = app.CreateClient();

        var none = await client.GetAsync("/players/me/export");
        await Assert.That(none.StatusCode).IsEqualTo(HttpStatusCode.NotFound);

        var grid = await PlayAndGiveUp(client);
        var response = await client.GetAsync("/players/me/export");

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(response.Content.Headers.ContentDisposition!.FileName).Contains("anime-grid-data");
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var grids = json.RootElement.GetProperty("grids");
        await Assert.That(grids.GetArrayLength()).IsEqualTo(1);
        await Assert.That(grids[0].GetProperty("date").GetString()).IsEqualTo(grid.Date!.Value.ToString("yyyy-MM-dd"));
        await Assert.That(grids[0].GetProperty("gaveUp").GetBoolean()).IsTrue();
    }

    [Test]
    public async Task Delete_RemovesTheDataAndTheCookie()
    {
        await using var app = new TestApp();
        var client = app.CreateClient();
        await PlayAndGiveUp(client);
        await Assert.That(await PlayerCount(app)).IsEqualTo(1);

        var response = await client.DeleteAsync("/players/me");

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.NoContent);
        var setCookie = string.Join(";", response.Headers.GetValues("Set-Cookie"));
        await Assert.That(setCookie).Contains("ag_player=;");

        await Assert.That(await PlayerCount(app)).IsEqualTo(0);
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<GridDbContext>();
            await Assert.That(await db.AnimeGrids.CountAsync()).IsEqualTo(0);
        }

        // The next visit starts over as a new player with a fresh grid.
        var fresh = await client.GetFromJsonAsync<GridStateDto>("/DailyAnimeGrid", Json);
        await Assert.That(fresh!.IsFinished).IsFalse();
    }

    [Test]
    public async Task Health_ReportsEachCheck()
    {
        await using var app = new TestApp();
        var client = app.CreateClient();

        // The anime data loads in the background; under a busy test run that can take a moment.
        var response = await client.GetAsync("/health");
        for (var i = 0; i < 50 && response.StatusCode == HttpStatusCode.ServiceUnavailable; i++)
        {
            await Task.Delay(100);
            response = await client.GetAsync("/health");
        }

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);

        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var checks = json.RootElement.GetProperty("checks");
        await Assert.That(checks.GetProperty("database").GetProperty("status").GetString()).IsEqualTo("Healthy");
        await Assert.That(checks.GetProperty("anime-data").GetProperty("status").GetString()).IsEqualTo("Healthy");
        // AniList is switched off in tests: degraded, not unhealthy.
        await Assert.That(checks.GetProperty("anilist-popularity").GetProperty("status").GetString()).IsEqualTo("Degraded");
        await Assert.That(json.RootElement.GetProperty("status").GetString()).IsEqualTo("Degraded");
    }
}
