using System.Net;
using System.Net.Http.Json;
using Aris.Moe.Anime.Grid.DataAccess;
using Aris.Moe.Anime.Grid.Dtos;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Aris.Moe.Anime.Grid.Tests.AccountApiTests;

namespace Aris.Moe.Anime.Grid.Tests;

/// <summary>
/// The production setup: one SQLite file with migrations, WAL, and the cookie keys stored in it.
/// </summary>
public class FileDatabaseTests
{
    private sealed class TempFolder : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"anime-grid-db-{Guid.NewGuid():N}");

        public string Database => System.IO.Path.Combine(Path, "anime-grid.db");

        public void Dispose()
        {
            // Pooled connections keep the file open.
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(Path, recursive: true); } catch (IOException) { }
        }
    }

    private static TestApp App(TempFolder folder) => new(settings: new Dictionary<string, string>
    {
        ["Database:UseSqliteInMemory"] = "false",
        ["ConnectionStrings:DefaultConnection"] = $"Data Source={folder.Database}"
    });

    [Test]
    public async Task Players_AndTheirCookies_SurviveARestart()
    {
        using var folder = new TempFolder();
        string cookie;
        await using (var first = App(folder))
        {
            var client = first.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
            var grid = await client.GetAsync("/DailyAnimeGrid");
            cookie = grid.Headers.GetValues("Set-Cookie").First().Split(';')[0];
            using var giveUp = new HttpRequestMessage(HttpMethod.Post, "/DailyAnimeGrid/GiveUp")
            {
                Content = JsonContent.Create(new GiveUpRequest(null), options: Json)
            };
            giveUp.Headers.Add("Cookie", cookie);
            await Assert.That((await client.SendAsync(giveUp)).StatusCode).IsEqualTo(HttpStatusCode.OK);

            using var scope = first.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<GridDbContext>();
            await Assert.That(await db.DataProtectionKeys.CountAsync()).IsGreaterThanOrEqualTo(1);
            var mode = await db.Database.SqlQueryRaw<string>("PRAGMA journal_mode").ToListAsync();
            await Assert.That(mode.Single()).IsEqualTo("wal");
        }

        await using var second = App(folder);
        var again = second.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        using var request = new HttpRequestMessage(HttpMethod.Get, "/players/me/stats");
        request.Headers.Add("Cookie", cookie);
        var stats = await (await again.SendAsync(request)).Content.ReadFromJsonAsync<PlayerStatsDto>(Json);

        // Same player (the cookie still decrypts) with the same history.
        await Assert.That(stats!.Played).IsEqualTo(1);
    }

    [Test]
    public async Task ManyPlayersAtOnce_DoNotTripOverLocks()
    {
        using var folder = new TempFolder();
        await using var app = App(folder);

        var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(async _ =>
        {
            var client = app.CreateClient();
            await client.GetAsync("/DailyAnimeGrid");
            var response = await client.PostAsJsonAsync("/DailyAnimeGrid/GiveUp", new GiveUpRequest(null), Json);
            return response.StatusCode;
        }));

        await Assert.That(results.All(s => s == HttpStatusCode.OK)).IsTrue();
        using var scope = app.Services.CreateScope();
        await Assert.That(await scope.ServiceProvider.GetRequiredService<GridDbContext>().Players.CountAsync()).IsEqualTo(20);
    }
}
