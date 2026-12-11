using System.Net;
using System.Net.Http.Json;
using Aris.Moe.Anime.Grid.Core;
using Aris.Moe.Anime.Grid.Core.Grid;
using Aris.Moe.Anime.Grid.Dtos;
using Microsoft.Extensions.DependencyInjection;

namespace Aris.Moe.Anime.Grid.Tests;

public class UnlistedGridApiTests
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

    private static async Task<AdminGridDraftDto> Draft(TestApp app)
    {
        var response = await app.CreateClient().SendAsync(Admin(HttpMethod.Post, "/admin/drafts"));
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<AdminGridDraftDto>(Json))!;
    }

    private static async Task<AdminUnlistedGridDto> Create(TestApp app, string? name = null)
    {
        var draft = await Draft(app);
        var response = await app.CreateClient()
            .SendAsync(Admin(HttpMethod.Post, "/admin/unlisted", new AdminCreateUnlistedGridRequest(draft.DraftId, name)));
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<AdminUnlistedGridDto>(Json))!;
    }

    private static async Task<int> Answer(TestApp app, Guid gridId, int index)
    {
        using var scope = app.Services.CreateScope();
        var grid = (await scope.ServiceProvider.GetRequiredService<IGridRepository>().Get(gridId))!;
        var (column, row) = grid.GetByIndex((uint)index)!.Value;
        return (await scope.ServiceProvider.GetRequiredService<IAnimeSearch>().Matches(column, row))[0].Id;
    }

    [Test]
    public async Task Admin_CreatesAndListsUnlistedGrids_OthersCant()
    {
        await using var app = new TestApp();

        var anonymous = await app.CreateClient().PostAsync("/admin/drafts", null);
        await Assert.That(anonymous.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);

        var created = await Create(app, "  For the Discord event  ");
        await Assert.That(created.LinkId.Length).IsEqualTo(22);
        await Assert.That(created.Name).IsEqualTo("For the Discord event");
        await Assert.That(created.Cells.Length).IsEqualTo(9);
        await Assert.That(created.Stats.Players).IsEqualTo(0);

        var listed = await app.CreateClient().SendAsync(Admin(HttpMethod.Get, "/admin/unlisted"));
        var list = (await listed.Content.ReadFromJsonAsync<AdminUnlistedGridDto[]>(Json))!;
        await Assert.That(list.Select(g => g.GridId)).IsEquivalentTo([created.GridId]);

        // The link token is separate from the grid ID.
        await Assert.That(created.LinkId).IsNotEqualTo(Aris.Moe.Anime.Grid.Services.ShareIds.Encode(created.GridId));

        var draft = await Draft(app);
        var tooLong = await app.CreateClient().SendAsync(Admin(HttpMethod.Post, "/admin/unlisted",
            new AdminCreateUnlistedGridRequest(draft.DraftId, new string('x', 101))));
        await Assert.That(tooLong.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
    }

    [Test]
    public async Task ADraft_IsOnlyTemporary_UntilSaved_AndSavesOnlyOnce()
    {
        await using var app = new TestApp();
        var draft = await Draft(app);
        await Assert.That(draft.Cells.Length).IsEqualTo(9);

        using (var scope = app.Services.CreateScope())
        {
            var grids = scope.ServiceProvider.GetRequiredService<IGridRepository>();
            await Assert.That(await grids.GetTemporary(draft.DraftId, TemporaryGridKind.Draft)).IsNotNull();
            await Assert.That(await grids.ListUnlisted()).IsEmpty();
        }

        var saved = await app.CreateClient().SendAsync(Admin(HttpMethod.Post, "/admin/unlisted",
            new AdminCreateUnlistedGridRequest(draft.DraftId, "Winter cup")));
        await Assert.That(saved.StatusCode).IsEqualTo(HttpStatusCode.Created);
        var grid = (await saved.Content.ReadFromJsonAsync<AdminUnlistedGridDto>(Json))!;
        // The saved grid is exactly the previewed one.
        await Assert.That(grid.GridId).IsEqualTo(draft.DraftId);
        await Assert.That(grid.Columns.Select(c => c.Identity)).IsEquivalentTo(draft.Columns.Select(c => c.Identity));
        using (var scope = app.Services.CreateScope())
        {
            // Kept for good: no longer a draft, so the cleanup leaves it alone.
            var grids = scope.ServiceProvider.GetRequiredService<IGridRepository>();
            await Assert.That(await grids.GetTemporary(draft.DraftId, TemporaryGridKind.Draft)).IsNull();
            await Assert.That(await grids.Get(draft.DraftId)).IsNotNull();
        }

        var again = await app.CreateClient().SendAsync(Admin(HttpMethod.Post, "/admin/unlisted",
            new AdminCreateUnlistedGridRequest(draft.DraftId, null)));
        await Assert.That(again.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        var unknown = await app.CreateClient().SendAsync(Admin(HttpMethod.Post, "/admin/unlisted",
            new AdminCreateUnlistedGridRequest(Guid.NewGuid(), null)));
        await Assert.That(unknown.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
    }

    [Test]
    public async Task LinkPreview_UsesTheGridsName_AndItsOwnBlurb()
    {
        await using var app = new TestApp();
        var named = await Create(app, "Winter <cup>");
        var unnamed = await Create(app);

        var html = await app.CreateClient().GetStringAsync($"/g/{named.LinkId}");
        await Assert.That(html).Contains("property=\"og:title\" content=\"Winter &lt;cup&gt;\"");
        await Assert.That(html).Contains("doesn&#x27;t count for stats");
        await Assert.That(html).Contains($"/unlisted/{named.LinkId}/image.png");
        await Assert.That(html).DoesNotContain("A daily anime puzzle");

        var plain = await app.CreateClient().GetStringAsync($"/g/{unnamed.LinkId}");
        await Assert.That(plain).Contains("property=\"og:title\" content=\"A special Anime Grid\"");

        var image = await app.CreateClient().GetAsync($"/unlisted/{named.LinkId}/image.png");
        await Assert.That(image.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(image.Content.Headers.ContentType!.MediaType).IsEqualTo("image/png");

        // A bad link still gets the app (which shows the error), just without a grid preview.
        var bad = await app.CreateClient().GetAsync($"/g/{new string('A', 22)}");
        await Assert.That(bad.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(await bad.Content.ReadAsStringAsync()).DoesNotContain("A special Anime Grid");
        var badImage = await app.CreateClient().GetAsync($"/unlisted/{new string('A', 22)}/image.png");
        await Assert.That(badImage.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
    }

    [Test]
    public async Task AnyoneWithTheLink_CanPlay_ButItNeverCountsAnywhere()
    {
        await using var app = new TestApp();
        var unlisted = await Create(app);
        var player = AccountApiTests.Browser(app);
        await AccountApiTests.Register(player, new FakeAuthenticator(), "Aris");

        var state = await player.GetFromJsonAsync<GridStateDto>($"/DailyAnimeGrid?unlisted={unlisted.LinkId}", Json);
        await Assert.That(state!.Date).IsNull();
        await Assert.That(state.UnlistedId).IsEqualTo(unlisted.LinkId);
        await Assert.That(state.Columns[0].Label).IsEqualTo(unlisted.Columns[0].Label);

        // A right guess, then give up: the round is over.
        var answer = await Answer(app, unlisted.GridId, 0);
        var guess = await player.PostAsJsonAsync("/DailyAnimeGrid/SetCell",
            new SetCellRequest(0, answer, null, unlisted.LinkId), Json);
        var guessed = (await guess.Content.ReadFromJsonAsync<SetCellResponse>(Json))!;
        await Assert.That(guessed.Success).IsTrue();
        await Assert.That(guessed.Grid.UnlistedId).IsEqualTo(unlisted.LinkId);

        var giveUp = await player.PostAsJsonAsync("/DailyAnimeGrid/GiveUp", new GiveUpRequest(null, unlisted.LinkId), Json);
        var over = (await giveUp.Content.ReadFromJsonAsync<GridStateDto>(Json))!;
        await Assert.That(over.IsFinished).IsTrue();
        await Assert.That(over.TotalScore).IsGreaterThan(0);
        // No result link (those are only for a day's grid).
        await Assert.That(over.ShareId).IsNull();

        var reveal = await player.GetAsync($"/DailyAnimeGrid/Reveal?unlisted={unlisted.LinkId}");
        await Assert.That(reveal.StatusCode).IsEqualTo(HttpStatusCode.OK);

        // Today's grid is separate and still fresh.
        var today = await player.GetFromJsonAsync<GridStateDto>("/DailyAnimeGrid", Json);
        await Assert.That(today!.GuessCount).IsEqualTo(0);
        await Assert.That(today.IsFinished).IsFalse();
        await Assert.That(today.UnlistedId).IsNull();

        // Not in stats, streaks, archive or leaderboards.
        var stats = await player.GetFromJsonAsync<PlayerStatsDto>("/players/me/stats", Json);
        await Assert.That(stats!.Finished).IsEqualTo(0);
        await Assert.That(stats.BestScore).IsEqualTo(0);
        await Assert.That(stats.CurrentStreak).IsEqualTo(0);
        var archive = await player.GetFromJsonAsync<ArchiveDto>("/DailyAnimeGrid/Archive", Json);
        await Assert.That(archive!.Entries.Any(e => e.Status == ArchiveStatus.Finished)).IsFalse();
        var leaderboard = await player.GetFromJsonAsync<LeaderboardDto>("/DailyAnimeGrid/Leaderboard?period=Week", Json);
        await Assert.That(leaderboard!.TotalPlayers).IsEqualTo(0);

        // The admin sees the play.
        var listed = await app.CreateClient().SendAsync(Admin(HttpMethod.Get, "/admin/unlisted"));
        var list = (await listed.Content.ReadFromJsonAsync<AdminUnlistedGridDto[]>(Json))!;
        await Assert.That(list[0].Stats.Players).IsEqualTo(1);
        await Assert.That(list[0].Stats.GaveUp).IsEqualTo(1);
    }

    [Test]
    public async Task AdminCanRenameAGrid_AndPlayersSeeTheName()
    {
        await using var app = new TestApp();
        var unlisted = await Create(app, "Winter cup");
        var player = app.CreateClient();

        var state = await player.GetFromJsonAsync<GridStateDto>($"/DailyAnimeGrid?unlisted={unlisted.LinkId}", Json);
        await Assert.That(state!.UnlistedName).IsEqualTo("Winter cup");

        var rename = await app.CreateClient().SendAsync(Admin(HttpMethod.Put, $"/admin/unlisted/{unlisted.GridId}/name",
            new AdminRenameUnlistedGridRequest(" Winter cup finals ")));
        await Assert.That(rename.StatusCode).IsEqualTo(HttpStatusCode.NoContent);
        state = await player.GetFromJsonAsync<GridStateDto>($"/DailyAnimeGrid?unlisted={unlisted.LinkId}", Json);
        await Assert.That(state!.UnlistedName).IsEqualTo("Winter cup finals");

        var cleared = await app.CreateClient().SendAsync(Admin(HttpMethod.Put, $"/admin/unlisted/{unlisted.GridId}/name",
            new AdminRenameUnlistedGridRequest("")));
        await Assert.That(cleared.StatusCode).IsEqualTo(HttpStatusCode.NoContent);
        state = await player.GetFromJsonAsync<GridStateDto>($"/DailyAnimeGrid?unlisted={unlisted.LinkId}", Json);
        await Assert.That(state!.UnlistedName).IsNull();

        var tooLong = await app.CreateClient().SendAsync(Admin(HttpMethod.Put, $"/admin/unlisted/{unlisted.GridId}/name",
            new AdminRenameUnlistedGridRequest(new string('x', 101))));
        await Assert.That(tooLong.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
        var missing = await app.CreateClient().SendAsync(Admin(HttpMethod.Put, $"/admin/unlisted/{Guid.NewGuid()}/name",
            new AdminRenameUnlistedGridRequest("x")));
        await Assert.That(missing.StatusCode).IsEqualTo(HttpStatusCode.NotFound);

        // Names never show for a day's grid.
        var today = await player.GetFromJsonAsync<GridStateDto>("/DailyAnimeGrid", Json);
        await Assert.That(today!.UnlistedName).IsNull();
    }

    [Test]
    public async Task UnknownOrGuessedLinks_AreNotFound()
    {
        await using var app = new TestApp();
        var unlisted = await Create(app);
        var client = app.CreateClient();

        foreach (var id in new[] { "nope", new string('A', 22), Aris.Moe.Anime.Grid.Services.ShareIds.Encode(unlisted.GridId) })
        {
            var response = await client.GetAsync($"/DailyAnimeGrid?unlisted={id}");
            await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        }
    }

    [Test]
    public async Task TurningOffALink_StopsPlay()
    {
        await using var app = new TestApp();
        var played = await Create(app);
        var unplayed = await Create(app);
        var client = app.CreateClient();
        (await client.GetAsync($"/DailyAnimeGrid?unlisted={played.LinkId}")).EnsureSuccessStatusCode();

        foreach (var grid in new[] { played, unplayed })
        {
            var deleted = await app.CreateClient().SendAsync(Admin(HttpMethod.Delete, $"/admin/unlisted/{grid.GridId}"));
            await Assert.That(deleted.StatusCode).IsEqualTo(HttpStatusCode.NoContent);
            var play = await client.GetAsync($"/DailyAnimeGrid?unlisted={grid.LinkId}");
            await Assert.That(play.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        }

        using var scope = app.Services.CreateScope();
        var grids = scope.ServiceProvider.GetRequiredService<IGridRepository>();
        // A played grid stays for its plays; an unplayed one is gone.
        await Assert.That(await grids.Get(played.GridId)).IsNotNull();
        await Assert.That(await grids.Get(unplayed.GridId)).IsNull();

        var again = await app.CreateClient().SendAsync(Admin(HttpMethod.Delete, $"/admin/unlisted/{played.GridId}"));
        await Assert.That(again.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
    }
}
