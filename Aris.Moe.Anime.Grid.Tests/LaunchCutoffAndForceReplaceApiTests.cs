using System.Net;
using System.Net.Http.Json;
using Aris.Moe.Anime.Grid.Core.Daily;
using Aris.Moe.Anime.Grid.Dtos;
using Microsoft.Extensions.DependencyInjection;

namespace Aris.Moe.Anime.Grid.Tests;

public class LaunchCutoffAndForceReplaceApiTests
{
    private static readonly System.Text.Json.JsonSerializerOptions Json = AccountApiTests.Json;

    private static DateOnly Today(TestApp app) => app.Services.GetRequiredService<IPuzzleClock>().Today;

    private static HttpRequestMessage Admin(HttpMethod method, string url, object? body = null)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Add("X-Admin-Key", TestApp.AdminKey);
        if (body != null)
            request.Content = JsonContent.Create(body, options: Json);
        return request;
    }

    private static async Task SetCutoff(HttpClient client, DateOnly? date)
    {
        var response = await client.SendAsync(Admin(HttpMethod.Put, "/admin/launch-cutoff", new AdminLaunchCutoffDto(date)));
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        var saved = await response.Content.ReadFromJsonAsync<AdminLaunchCutoffDto>(Json);
        await Assert.That(saved!.FirstVisibleDate).IsEqualTo(date);
    }

    /// <summary>
    /// A signed-in player with a display name who gave up on today's grid, so they are on the leaderboard.
    /// Returns the share ID.
    /// </summary>
    private static async Task<string> PlayToday(TestApp app, HttpClient player)
    {
        await AccountApiTests.Register(player, new FakeAuthenticator(), "Aris");
        await player.GetAsync("/DailyAnimeGrid");
        var giveUp = await player.PostAsJsonAsync("/DailyAnimeGrid/GiveUp", new GiveUpRequest(null), Json);
        var state = (await giveUp.Content.ReadFromJsonAsync<GridStateDto>(Json))!;
        await Assert.That(state.ShareId).IsNotNull();
        return state.ShareId!;
    }

    private record Visibility(HttpStatusCode Play, bool InArchive, int StatsPlayed, int LeaderboardPlayers,
        HttpStatusCode Shared);

    private static async Task<Visibility> Look(HttpClient player, string shareId, DateOnly today)
    {
        var play = await player.GetAsync($"/DailyAnimeGrid?date={today:yyyy-MM-dd}");
        var archive = await player.GetFromJsonAsync<ArchiveDto>("/DailyAnimeGrid/Archive", Json);
        var stats = await player.GetFromJsonAsync<PlayerStatsDto>("/players/me/stats", Json);
        var leaderboard = await player.GetFromJsonAsync<LeaderboardDto>("/DailyAnimeGrid/Leaderboard?period=Week", Json);
        var shared = await player.GetAsync($"/shared/{shareId}");
        return new Visibility(play.StatusCode, archive!.Entries.Any(e => e.Date == today), stats!.Played,
            leaderboard!.TotalPlayers, shared.StatusCode);
    }

    [Test]
    public async Task Cutoff_HidesEarlierDays_AndMovingItBackRestoresThem()
    {
        await using var app = new TestApp();
        var player = AccountApiTests.Browser(app);
        var admin = app.CreateClient();
        var today = Today(app);
        var shareId = await PlayToday(app, player);

        var visible = new Visibility(HttpStatusCode.OK, true, 1, 1, HttpStatusCode.OK);
        await Assert.That(await Look(player, shareId, today)).IsEqualTo(visible);

        // Launching tomorrow hides today everywhere.
        await SetCutoff(admin, today.AddDays(1));
        await Assert.That(await Look(player, shareId, today))
            .IsEqualTo(new Visibility(HttpStatusCode.NotFound, false, 0, 0, HttpStatusCode.NotFound));
        var image = await player.GetAsync($"/shared/{shareId}/image.png");
        await Assert.That(image.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        var guess = await player.PostAsJsonAsync("/DailyAnimeGrid/GiveUp", new GiveUpRequest(today), Json);
        await Assert.That(guess.StatusCode).IsEqualTo(HttpStatusCode.NotFound);

        // The cutoff day itself is visible, and nothing was deleted.
        await SetCutoff(admin, today);
        await Assert.That(await Look(player, shareId, today)).IsEqualTo(visible);

        await SetCutoff(admin, today.AddDays(1));
        await SetCutoff(admin, null);
        await Assert.That(await Look(player, shareId, today)).IsEqualTo(visible);
    }

    [Test]
    public async Task Cutoff_IsReadableAndStartsEmpty()
    {
        await using var app = new TestApp();
        var admin = app.CreateClient();

        var unauthorized = await admin.GetAsync("/admin/launch-cutoff");
        await Assert.That(unauthorized.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);

        var response = await admin.SendAsync(Admin(HttpMethod.Get, "/admin/launch-cutoff"));
        var cutoff = await response.Content.ReadFromJsonAsync<AdminLaunchCutoffDto>(Json);
        await Assert.That(cutoff!.FirstVisibleDate).IsNull();
    }

    [Test]
    public async Task ForceReplace_VoidsPlays_AndPlayersStartFresh()
    {
        await using var app = new TestApp();
        var player = AccountApiTests.Browser(app);
        var admin = app.CreateClient();
        var today = Today(app);
        var shareId = await PlayToday(app, player);

        var blocked = await admin.SendAsync(Admin(HttpMethod.Put, $"/admin/daily/{today:yyyy-MM-dd}/replace"));
        await Assert.That(blocked.StatusCode).IsEqualTo(HttpStatusCode.Conflict);
        await Assert.That((await blocked.Content.ReadFromJsonAsync<ErrorDto>(Json))!.Message).Contains("1 time");

        var replaced = await admin.SendAsync(Admin(HttpMethod.Put, $"/admin/daily/{today:yyyy-MM-dd}/replace?force=true"));
        await Assert.That(replaced.StatusCode).IsEqualTo(HttpStatusCode.OK);
        var preview = (await replaced.Content.ReadFromJsonAsync<AdminDailyPreviewDto>(Json))!;
        await Assert.That(preview.HasBeenPlayed).IsFalse();

        // The old play is gone from everything players see; opening the day starts the new grid.
        var state = await player.GetFromJsonAsync<GridStateDto>("/DailyAnimeGrid", Json);
        await Assert.That(state!.IsFinished).IsFalse();
        await Assert.That(state.GuessCount).IsEqualTo(0);
        var archive = await player.GetFromJsonAsync<ArchiveDto>("/DailyAnimeGrid/Archive", Json);
        await Assert.That(archive!.Entries.Single(e => e.Date == today).Status).IsEqualTo(ArchiveStatus.InProgress);
        var stats = await player.GetFromJsonAsync<PlayerStatsDto>("/players/me/stats", Json);
        await Assert.That(stats!.Finished).IsEqualTo(0);
        var leaderboard = await player.GetFromJsonAsync<LeaderboardDto>("/DailyAnimeGrid/Leaderboard", Json);
        await Assert.That(leaderboard!.TotalPlayers).IsEqualTo(0);
        var shared = await player.GetAsync($"/shared/{shareId}");
        await Assert.That(shared.StatusCode).IsEqualTo(HttpStatusCode.NotFound);

        // The voided play is still in the player's data export.
        var export = await player.GetStringAsync("/players/me/export");
        await Assert.That(export).Contains("\"gaveUp\": true");
    }
}
