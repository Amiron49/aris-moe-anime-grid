using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Aris.Moe.Anime.Grid.Core;
using Aris.Moe.Anime.Grid.Core.Daily;
using Aris.Moe.Anime.Grid.Core.Grid;
using Aris.Moe.Anime.Grid.DataAccess;
using Aris.Moe.Anime.Grid.Dtos;
using Aris.Moe.Anime.Grid.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Aris.Moe.Anime.Grid.Tests;

public class AdminScoresApiTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private static HttpClient WithKey(TestApp app)
    {
        var client = app.CreateClient();
        client.DefaultRequestHeaders.Add("X-Admin-Key", TestApp.AdminKey);
        return client;
    }

    private static async Task<int[]> TodaysAnswers(TestApp app, int index)
    {
        using var scope = app.Services.CreateScope();
        var today = scope.ServiceProvider.GetRequiredService<IPuzzleClock>().Today;
        var grid = (await scope.ServiceProvider.GetRequiredService<IDailyPuzzleService>().GetForDate(today))!;
        var (column, row) = grid.GetByIndex((uint)index)!.Value;
        var search = scope.ServiceProvider.GetRequiredService<IAnimeSearch>();
        return (await search.Matches(column, row)).Select(a => a.Id).ToArray();
    }

    private static async Task<int> PlayOneCell(TestApp app, HttpClient player)
    {
        await player.GetAsync("/DailyAnimeGrid");
        var answer = (await TodaysAnswers(app, 0))[0];
        var response = await player.PostAsJsonAsync("/DailyAnimeGrid/SetCell", new SetCellRequest(0, answer, null), Json);
        var result = (await response.Content.ReadFromJsonAsync<SetCellResponse>(Json))!;
        return result.Grid.Cells[0].Score!.Value;
    }

    private static async Task SetAllStoredScores(TestApp app, int score)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GridDbContext>();
        await db.AnimeGridEntries.ExecuteUpdateAsync(set => set.SetProperty(e => e.CellScore, score));
    }

    private static async Task<int[]> StoredScores(TestApp app)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GridDbContext>();
        return await db.AnimeGridEntries.Select(e => e.CellScore).ToArrayAsync();
    }

    [Test]
    public async Task NeedsAnAdmin()
    {
        await using var app = new TestApp();
        var player = AccountApiTests.Browser(app);
        await player.GetAsync("/DailyAnimeGrid");

        await Assert.That((await player.GetAsync("/admin/scores/recalculation")).StatusCode).IsNotEqualTo(HttpStatusCode.OK);
        await Assert.That((await player.PostAsync("/admin/scores/recalculation", null)).StatusCode)
            .IsNotEqualTo(HttpStatusCode.Accepted);
    }

    [Test]
    public async Task Recalculate_RewritesStoredScoresWithTheCurrentFormula()
    {
        await using var app = new TestApp(settings: new Dictionary<string, string> { ["Scoring:RecalculationBatchSize"] = "1" });
        var expected = await PlayOneCell(app, AccountApiTests.Browser(app));
        await PlayOneCell(app, AccountApiTests.Browser(app));
        await SetAllStoredScores(app, 3); // as if scored with an older formula

        var admin = WithKey(app);
        var idle = await admin.GetFromJsonAsync<ScoreRecalculationStatusDto>("/admin/scores/recalculation", Json);
        await Assert.That(idle!.State).IsEqualTo(ScoreRecalculationState.Idle);

        var start = await admin.PostAsync("/admin/scores/recalculation", null);
        await Assert.That(start.StatusCode).IsEqualTo(HttpStatusCode.Accepted);
        await app.Services.GetRequiredService<ScoreRecalculationService>().Running;

        var done = (await admin.GetFromJsonAsync<ScoreRecalculationStatusDto>("/admin/scores/recalculation", Json))!;
        await Assert.That(done.State).IsEqualTo(ScoreRecalculationState.Finished);
        await Assert.That(done.AnimeTotal).IsEqualTo(1);
        await Assert.That(done.AnimeDone).IsEqualTo(1);
        await Assert.That(done.EntriesChanged).IsEqualTo(2);
        await Assert.That(done.FinishedAt).IsNotNull();
        await Assert.That(await StoredScores(app)).IsEquivalentTo(new[] { expected, expected });

        // A second run finds nothing to change.
        await admin.PostAsync("/admin/scores/recalculation", null);
        await app.Services.GetRequiredService<ScoreRecalculationService>().Running;
        var again = (await admin.GetFromJsonAsync<ScoreRecalculationStatusDto>("/admin/scores/recalculation", Json))!;
        await Assert.That(again.EntriesChanged).IsEqualTo(0);
    }
}
