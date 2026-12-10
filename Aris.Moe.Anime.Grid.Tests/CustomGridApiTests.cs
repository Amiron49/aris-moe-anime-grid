using System.Net;
using System.Net.Http.Json;
using Aris.Moe.Anime.Grid.Core;
using Aris.Moe.Anime.Grid.Core.Daily;
using Aris.Moe.Anime.Grid.Core.Grid;
using Aris.Moe.Anime.Grid.Dtos;
using Aris.Moe.Anime.Grid.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Aris.Moe.Anime.Grid.Tests;

public class CustomGridApiTests
{
    private static readonly System.Text.Json.JsonSerializerOptions Json = AccountApiTests.Json;

    private static HttpRequestMessage Admin(HttpMethod method, string url, object? body = null)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Add("X-Admin-Key", TestApp.AdminKey);
        if (body != null)
            request.Content = JsonContent.Create(body, options: Json);
        return request;
    }

    private static async Task<AdminCustomGridDto> Create(HttpClient admin, string? name = "Friday night",
        GridGenerationMode? mode = null)
    {
        var response = await admin.SendAsync(Admin(HttpMethod.Post, "/admin/grids",
            new AdminCreateCustomGridRequest(mode, null, name)));
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<AdminCustomGridDto>(Json))!;
    }

    private static async Task<int> AnswerFor(TestApp app, Guid gridId, int index)
    {
        using var scope = app.Services.CreateScope();
        var grid = (await scope.ServiceProvider.GetRequiredService<IGridRepository>().Get(gridId))!;
        var (column, row) = grid.GetByIndex((uint)index)!.Value;
        return (await scope.ServiceProvider.GetRequiredService<IAnimeSearch>().Matches(column, row))[0].Id;
    }

    [Test]
    public async Task OnlyAdmins_CanCreateOrList()
    {
        await using var app = new TestApp();
        var client = app.CreateClient();

        var create = await client.PostAsJsonAsync("/admin/grids", new AdminCreateCustomGridRequest(null, null, null), Json);
        await Assert.That(create.IsSuccessStatusCode).IsFalse();
        var list = await client.GetAsync("/admin/grids");
        await Assert.That(list.IsSuccessStatusCode).IsFalse();
    }

    [Test]
    public async Task Create_HasNoDate_AndIsListed()
    {
        await using var app = new TestApp();
        var admin = app.CreateClient();
        var today = app.Services.GetRequiredService<IPuzzleClock>().Today;

        var created = await Create(admin, "  Friday night  ", GridGenerationMode.Hardest);
        await Assert.That(created.Name).IsEqualTo("Friday night");
        await Assert.That(created.Link).IsEqualTo(ShareIds.Encode(created.GridId));
        await Assert.That(created.Cells.Length).IsEqualTo(9);

        var list = await (await admin.SendAsync(Admin(HttpMethod.Get, "/admin/grids")))
            .Content.ReadFromJsonAsync<AdminCustomGridDto[]>(Json);
        await Assert.That(list!.Select(g => g.GridId)).Contains(created.GridId);

        // Not scheduled on any day.
        var schedule = await (await admin.SendAsync(Admin(HttpMethod.Get,
                $"/admin/daily?from={today.AddDays(-30):yyyy-MM-dd}&to={today.AddDays(30):yyyy-MM-dd}")))
            .Content.ReadFromJsonAsync<AdminDailyPreviewDto[]>(Json);
        await Assert.That(schedule!.Select(s => s.GridId)).DoesNotContain(created.GridId);
    }

    [Test]
    public async Task Create_RejectsALongName()
    {
        await using var app = new TestApp();
        var response = await app.CreateClient().SendAsync(Admin(HttpMethod.Post, "/admin/grids",
            new AdminCreateCustomGridRequest(null, null, new string('x', 81))));
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
    }

    [Test]
    public async Task Player_PlaysThroughTheLink()
    {
        await using var app = new TestApp();
        var created = await Create(app.CreateClient());
        var player = app.CreateClient();

        var state = await player.GetFromJsonAsync<GridStateDto>($"/DailyAnimeGrid?link={created.Link}", Json);
        await Assert.That(state!.Date).IsNull();
        await Assert.That(state.Link).IsEqualTo(created.Link);
        await Assert.That(state.Name).IsEqualTo("Friday night");
        await Assert.That(state.Columns[0].Label).IsEqualTo(created.Columns[0].Label);

        var answer = await AnswerFor(app, created.GridId, 0);
        var guess = await player.PostAsJsonAsync("/DailyAnimeGrid/SetCell",
            new SetCellRequest(0, answer, null, created.Link), Json);
        var afterGuess = (await guess.Content.ReadFromJsonAsync<SetCellResponse>(Json))!;
        await Assert.That(afterGuess.Success).IsTrue();
        await Assert.That(afterGuess.Grid.Link).IsEqualTo(created.Link);

        // Today's daily grid is a separate game.
        var daily = await player.GetFromJsonAsync<GridStateDto>("/DailyAnimeGrid", Json);
        await Assert.That(daily!.GuessCount).IsEqualTo(0);
        await Assert.That(daily.Link).IsNull();

        var giveUp = await player.PostAsJsonAsync("/DailyAnimeGrid/GiveUp", new GiveUpRequest(null, created.Link), Json);
        var finished = (await giveUp.Content.ReadFromJsonAsync<GridStateDto>(Json))!;
        await Assert.That(finished.IsFinished).IsTrue();
        await Assert.That(finished.ShareId).IsNull();
        await Assert.That(finished.Cells[0].Anime!.Id).IsEqualTo(answer);

        var reveal = await player.GetFromJsonAsync<RevealDto>($"/DailyAnimeGrid/Reveal?link={created.Link}", Json);
        await Assert.That(reveal!.Date).IsNull();
        await Assert.That(reveal.Cells.Length).IsEqualTo(9);

        var listed = await (await app.CreateClient().SendAsync(Admin(HttpMethod.Get, "/admin/grids")))
            .Content.ReadFromJsonAsync<AdminCustomGridDto[]>(Json);
        var stats = listed!.Single(g => g.GridId == created.GridId).Stats;
        await Assert.That(stats.Players).IsEqualTo(1);
        await Assert.That(stats.GaveUp).IsEqualTo(1);
    }

    [Test]
    public async Task Plays_StayOutOfStatsArchiveAndLeaderboard()
    {
        await using var app = new TestApp();
        var created = await Create(app.CreateClient());
        var player = AccountApiTests.Browser(app);
        await AccountApiTests.Register(player, new FakeAuthenticator(), "Aris");

        await player.GetAsync($"/DailyAnimeGrid?link={created.Link}");
        var answer = await AnswerFor(app, created.GridId, 0);
        await player.PostAsJsonAsync("/DailyAnimeGrid/SetCell", new SetCellRequest(0, answer, null, created.Link), Json);
        var giveUp = await player.PostAsJsonAsync("/DailyAnimeGrid/GiveUp", new GiveUpRequest(null, created.Link), Json);
        await Assert.That(giveUp.StatusCode).IsEqualTo(HttpStatusCode.OK);

        var stats = await player.GetFromJsonAsync<PlayerStatsDto>("/players/me/stats", Json);
        await Assert.That(stats!.Played).IsEqualTo(0);
        await Assert.That(stats.Finished).IsEqualTo(0);
        await Assert.That(stats.BestScore).IsEqualTo(0);
        await Assert.That(stats.CurrentStreak).IsEqualTo(0);

        foreach (var period in new[] { "Day", "Week", "Month" })
        {
            var board = await player.GetFromJsonAsync<LeaderboardDto>($"/DailyAnimeGrid/Leaderboard?period={period}", Json);
            await Assert.That(board!.TotalPlayers).IsEqualTo(0);
        }

        var archive = await player.GetFromJsonAsync<ArchiveDto>("/DailyAnimeGrid/Archive", Json);
        await Assert.That(archive!.Entries.Any(e => e.Status != ArchiveStatus.NotStarted)).IsFalse();
    }

    [Test]
    public async Task UnknownOrDailyLink_IsNotFound()
    {
        await using var app = new TestApp();
        var player = app.CreateClient();
        var todays = await player.GetFromJsonAsync<GridStateDto>("/DailyAnimeGrid", Json);

        // A daily grid's id is not a custom grid link, so future daily grids can't be opened early this way.
        using var scope = app.Services.CreateScope();
        var today = scope.ServiceProvider.GetRequiredService<IPuzzleClock>().Today;
        var daily = scope.ServiceProvider.GetRequiredService<IDailyPuzzleService>();
        // The background scheduler may not have reached tomorrow yet.
        await daily.EnsureScheduled();
        var tomorrow = await daily.GetForDate(today.AddDays(1));
        foreach (var link in new[] { "nonsense", ShareIds.Encode(Guid.NewGuid()), ShareIds.Encode(tomorrow!.Id) })
        {
            var response = await player.GetAsync($"/DailyAnimeGrid?link={link}");
            await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        }

        await Assert.That(todays!.Date).IsNotNull();
    }

    [Test]
    public async Task Delete_TakesTheLinkDown()
    {
        await using var app = new TestApp();
        var admin = app.CreateClient();
        var created = await Create(admin);
        var player = app.CreateClient();
        await player.GetAsync($"/DailyAnimeGrid?link={created.Link}");

        var delete = await admin.SendAsync(Admin(HttpMethod.Delete, $"/admin/grids/{created.GridId}"));
        await Assert.That(delete.StatusCode).IsEqualTo(HttpStatusCode.NoContent);

        var after = await player.GetAsync($"/DailyAnimeGrid?link={created.Link}");
        await Assert.That(after.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        var again = await admin.SendAsync(Admin(HttpMethod.Delete, $"/admin/grids/{created.GridId}"));
        await Assert.That(again.StatusCode).IsEqualTo(HttpStatusCode.NotFound);

        // The player's stats still don't see the old play.
        var stats = await player.GetFromJsonAsync<PlayerStatsDto>("/players/me/stats", Json);
        await Assert.That(stats!.Played).IsEqualTo(0);
    }

    [Test]
    public async Task Search_UsesTheCustomGrid()
    {
        await using var app = new TestApp();
        var created = await Create(app.CreateClient());
        var response = await app.CreateClient().GetAsync($"/anime/search?q=Test&link={created.Link}");
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
    }
}
