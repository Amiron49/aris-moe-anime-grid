using System.Net;
using System.Net.Http.Json;
using Aris.Moe.Anime.Grid.Core;
using Aris.Moe.Anime.Grid.Core.Grid;
using Aris.Moe.Anime.Grid.DataAccess;
using Aris.Moe.Anime.Grid.Dtos;
using Aris.Moe.Anime.Grid.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Aris.Moe.Anime.Grid.Tests;

public class PracticeApiTests
{
    private static readonly System.Text.Json.JsonSerializerOptions Json = AccountApiTests.Json;

    private static async Task<PracticeGridDto> Create(HttpClient player)
    {
        var response = await player.PostAsync("/Practice", null);
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<PracticeGridDto>(Json))!;
    }

    private static async Task<int> Answer(TestApp app, string linkId, int index)
    {
        using var scope = app.Services.CreateScope();
        var grids = scope.ServiceProvider.GetRequiredService<IGridRepository>();
        var practice = (await grids.GetTemporaryByToken(ShareIds.Decode(linkId)!.Value, TemporaryGridKind.Practice))!;
        var (column, row) = practice.Grid.GetByIndex((uint)index)!.Value;
        return (await scope.ServiceProvider.GetRequiredService<IAnimeSearch>().Matches(column, row))[0].Id;
    }

    [Test]
    public async Task AGuest_MakesAndPlaysAPracticeGrid_ButItNeverCountsAnywhere()
    {
        await using var app = new TestApp();
        var player = AccountApiTests.Browser(app);

        var empty = await player.GetFromJsonAsync<PracticeOverviewDto>("/Practice", Json);
        await Assert.That(empty!.Grids).IsEmpty();
        await Assert.That(empty.LifetimeHours).IsEqualTo(24);
        await Assert.That(empty.Enabled).IsTrue();

        var practice = await Create(player);
        await Assert.That(practice.LinkId.Length).IsEqualTo(22);
        await Assert.That(practice.ExpiresAt - practice.CreatedAt).IsEqualTo(TimeSpan.FromHours(24));
        await Assert.That(practice.Slots).IsEqualTo(9);

        var state = await player.GetFromJsonAsync<GridStateDto>($"/DailyAnimeGrid?unlisted={practice.LinkId}", Json);
        await Assert.That(state!.Date).IsNull();
        await Assert.That(state.UnlistedId).IsEqualTo(practice.LinkId);
        await Assert.That(state.PracticeExpiresAt).IsEqualTo(practice.ExpiresAt);

        var answer = await Answer(app, practice.LinkId, 0);
        var guess = await player.PostAsJsonAsync("/DailyAnimeGrid/SetCell",
            new SetCellRequest(0, answer, null, practice.LinkId), Json);
        await Assert.That((await guess.Content.ReadFromJsonAsync<SetCellResponse>(Json))!.Success).IsTrue();
        var giveUp = await player.PostAsJsonAsync("/DailyAnimeGrid/GiveUp", new GiveUpRequest(null, practice.LinkId), Json);
        var over = (await giveUp.Content.ReadFromJsonAsync<GridStateDto>(Json))!;
        await Assert.That(over.IsFinished).IsTrue();
        await Assert.That(over.ShareId).IsNull();

        var listed = await player.GetFromJsonAsync<PracticeOverviewDto>("/Practice", Json);
        await Assert.That(listed!.Grids.Length).IsEqualTo(1);
        await Assert.That(listed.Grids[0].Filled).IsEqualTo(1);
        await Assert.That(listed.Grids[0].IsFinished).IsTrue();
        await Assert.That(listed.Grids[0].Score).IsEqualTo(over.TotalScore);

        // Anyone with the link can play it too, but it is only in its maker's list.
        var friend = AccountApiTests.Browser(app);
        var theirs = await friend.GetFromJsonAsync<GridStateDto>($"/DailyAnimeGrid?unlisted={practice.LinkId}", Json);
        await Assert.That(theirs!.GuessCount).IsEqualTo(0);
        await Assert.That((await friend.GetFromJsonAsync<PracticeOverviewDto>("/Practice", Json))!.Grids).IsEmpty();

        // Not in stats, streaks, archive or leaderboards.
        var stats = await player.GetFromJsonAsync<PlayerStatsDto>("/players/me/stats", Json);
        await Assert.That(stats!.Finished).IsEqualTo(0);
        await Assert.That(stats.CurrentStreak).IsEqualTo(0);
        var archive = await player.GetFromJsonAsync<ArchiveDto>("/DailyAnimeGrid/Archive", Json);
        await Assert.That(archive!.Entries.Any(e => e.Status == ArchiveStatus.Finished)).IsFalse();
        var leaderboard = await player.GetFromJsonAsync<LeaderboardDto>("/DailyAnimeGrid/Leaderboard?period=Week", Json);
        await Assert.That(leaderboard!.TotalPlayers).IsEqualTo(0);
    }

    private static async Task<int[]> Answers(TestApp app, GridDefinition grid, int index)
    {
        using var scope = app.Services.CreateScope();
        var (column, row) = grid.GetByIndex((uint)index)!.Value;
        return (await scope.ServiceProvider.GetRequiredService<IAnimeSearch>().Matches(column, row)).Select(a => a.Id)
            .ToArray();
    }

    [Test]
    public async Task OnAPracticeGrid_PicksCanBeChangedAndRemoved_UntilGivingUp()
    {
        await using var app = new TestApp();
        var player = AccountApiTests.Browser(app);
        var practice = await Create(player);
        GridDefinition definition;
        using (var scope = app.Services.CreateScope())
            definition = (await scope.ServiceProvider.GetRequiredService<IGridRepository>()
                .GetTemporaryByToken(ShareIds.Decode(practice.LinkId)!.Value, TemporaryGridKind.Practice))!.Grid;

        // Fill every cell (each with its first answer not used elsewhere): the grid is finished.
        var used = new HashSet<int>();
        GridStateDto state = null!;
        for (var i = 0; i < definition.Slots; i++)
        {
            var answer = (await Answers(app, definition, i)).First(used.Add);
            var response = await player.PostAsJsonAsync("/DailyAnimeGrid/SetCell",
                new SetCellRequest(i, answer, null, practice.LinkId), Json);
            state = (await response.Content.ReadFromJsonAsync<SetCellResponse>(Json))!.Grid;
        }
        await Assert.That(state.IsFinished).IsTrue();

        // Re-pick a filled cell with another fitting anime.
        var other = (await Answers(app, definition, 0)).First(id => !used.Contains(id));
        var repick = await player.PostAsJsonAsync("/DailyAnimeGrid/SetCell",
            new SetCellRequest(0, other, null, practice.LinkId), Json);
        var repicked = (await repick.Content.ReadFromJsonAsync<SetCellResponse>(Json))!;
        await Assert.That(repicked.Success).IsTrue();
        await Assert.That(repicked.Grid.Cells.Single(c => c.Index == 0).Anime!.Id).IsEqualTo(other);

        // Remove a pick: the grid is open again.
        var clear = await player.PostAsJsonAsync("/DailyAnimeGrid/ClearCell", new ClearCellRequest(4, practice.LinkId), Json);
        await Assert.That(clear.StatusCode).IsEqualTo(HttpStatusCode.OK);
        var cleared = (await clear.Content.ReadFromJsonAsync<GridStateDto>(Json))!;
        await Assert.That(cleared.Cells.Single(c => c.Index == 4).Anime).IsNull();
        await Assert.That(cleared.IsFinished).IsFalse();
        var again = await player.PostAsJsonAsync("/DailyAnimeGrid/ClearCell", new ClearCellRequest(4, practice.LinkId), Json);
        await Assert.That(again.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);

        // After giving up, picks are final.
        await player.PostAsJsonAsync("/DailyAnimeGrid/GiveUp", new GiveUpRequest(null, practice.LinkId), Json);
        var late = await player.PostAsJsonAsync("/DailyAnimeGrid/ClearCell", new ClearCellRequest(0, practice.LinkId), Json);
        await Assert.That(late.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
    }

    [Test]
    public async Task OnADaysGrid_PicksStayFinal()
    {
        await using var app = new TestApp();
        var player = AccountApiTests.Browser(app);
        var today = (await player.GetFromJsonAsync<GridStateDto>("/DailyAnimeGrid", Json))!;
        await Assert.That(today.PracticeExpiresAt).IsNull();
        GridDefinition definition;
        using (var scope = app.Services.CreateScope())
            definition = (await scope.ServiceProvider.GetRequiredService<Core.Daily.IDailyPuzzleService>()
                .GetForDate(today.Today))!;

        var answers = await Answers(app, definition, 0);
        await player.PostAsJsonAsync("/DailyAnimeGrid/SetCell", new SetCellRequest(0, answers[0], null), Json);
        var repick = await player.PostAsJsonAsync("/DailyAnimeGrid/SetCell", new SetCellRequest(0, answers[1], null), Json);
        var result = (await repick.Content.ReadFromJsonAsync<SetCellResponse>(Json))!;
        await Assert.That(result.Success).IsFalse();
        await Assert.That(result.Counted).IsFalse();
        await Assert.That(result.Grid.Cells.Single(c => c.Index == 0).Anime!.Id).IsEqualTo(answers[0]);
    }

    [Test]
    public async Task AnExpiredPracticeGrid_IsDeleted_WithEveryPlay()
    {
        await using var app = new TestApp();
        var player = AccountApiTests.Browser(app);
        var practice = await Create(player);
        await player.GetFromJsonAsync<GridStateDto>($"/DailyAnimeGrid?unlisted={practice.LinkId}", Json);

        Guid gridId;
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<GridDbContext>();
            var row = await db.TemporaryGrids.SingleAsync();
            gridId = row.GridDefinitionId;
            await Assert.That(await db.AnimeGrids.CountAsync(g => g.GridDefinitionId == gridId)).IsEqualTo(1);
            row.ExpiresAt = DateTime.UtcNow.AddSeconds(-1);
            await db.SaveChangesAsync();
        }

        // Expired: gone for players even before the cleanup runs.
        var gone = await player.GetAsync($"/DailyAnimeGrid?unlisted={practice.LinkId}");
        await Assert.That(gone.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        await Assert.That((await player.GetFromJsonAsync<PracticeOverviewDto>("/Practice", Json))!.Grids).IsEmpty();

        var cleanup = app.Services.GetServices<IHostedService>().OfType<TemporaryGridCleanupService>().Single();
        await Assert.That(await cleanup.RunOnce(CancellationToken.None)).IsEqualTo(1);

        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<GridDbContext>();
            await Assert.That(await db.TemporaryGrids.CountAsync()).IsEqualTo(0);
            await Assert.That(await db.GridDefinitions.AnyAsync(g => g.Id == gridId)).IsFalse();
            await Assert.That(await db.AnimeGrids.AnyAsync(g => g.GridDefinitionId == gridId)).IsFalse();
        }
    }

    [Test]
    public async Task APlayer_CanOnlyHaveSoMany()
    {
        await using var app = new TestApp(settings: new Dictionary<string, string>
        {
            ["TemporaryGrids:MaxPracticeGridsPerPlayer"] = "2",
            ["TemporaryGrids:MaxPracticeGrids"] = "3"
        });
        var player = AccountApiTests.Browser(app);
        await Create(player);
        await Create(player);

        var third = await player.PostAsync("/Practice", null);
        await Assert.That(third.StatusCode).IsEqualTo(HttpStatusCode.TooManyRequests);
        await Assert.That((await third.Content.ReadFromJsonAsync<ErrorDto>(Json))!.Message).Contains("24 hours");

        // Everyone together has a cap too.
        var other = AccountApiTests.Browser(app);
        await Create(other);
        var full = await other.PostAsync("/Practice", null);
        await Assert.That(full.StatusCode).IsEqualTo(HttpStatusCode.ServiceUnavailable);
    }

    [Test]
    public async Task PracticeCanBeTurnedOff()
    {
        await using var app = new TestApp(settings: new Dictionary<string, string>
        {
            ["TemporaryGrids:PracticeEnabled"] = "false"
        });
        var player = AccountApiTests.Browser(app);
        var refused = await player.PostAsync("/Practice", null);
        await Assert.That(refused.StatusCode).IsEqualTo(HttpStatusCode.ServiceUnavailable);
        await Assert.That((await player.GetFromJsonAsync<PracticeOverviewDto>("/Practice", Json))!.Enabled).IsFalse();
    }

    [Test]
    public async Task ADraftLink_CantBePlayedAsPractice()
    {
        await using var app = new TestApp();
        using var scope = app.Services.CreateScope();
        var grids = scope.ServiceProvider.GetRequiredService<IGridRepository>();
        var draft = await grids.SaveTemporary(DailyDraftGrid(scope), TemporaryGridKind.Draft, null, TimeSpan.FromHours(1));

        var response = await app.CreateClient().GetAsync($"/DailyAnimeGrid?unlisted={ShareIds.Encode(draft.Token)}");
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
    }

    private static GridDefinition DailyDraftGrid(IServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<Core.Daily.IDailyPuzzleService>()
            .GenerateUnsaved(null, null).GetAwaiter().GetResult().Value;
}
