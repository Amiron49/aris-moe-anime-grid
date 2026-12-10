using System.Net;
using System.Net.Http.Json;
using Aris.Moe.Anime.Grid.Core.Daily;
using Aris.Moe.Anime.Grid.Dtos;
using Microsoft.Extensions.DependencyInjection;

namespace Aris.Moe.Anime.Grid.Tests;

/// <summary>
/// A day's grid can be generated or rerolled from a previewed draft, so the admin keeps exactly what they looked at.
/// </summary>
public class DailyDraftApiTests
{
    private static readonly System.Text.Json.JsonSerializerOptions Json = AccountApiTests.Json;

    private static HttpRequestMessage Admin(HttpMethod method, string url)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Add("X-Admin-Key", TestApp.AdminKey);
        return request;
    }

    private static async Task<AdminGridDraftDto> Draft(TestApp app, DateOnly date)
    {
        var response = await app.CreateClient().SendAsync(Admin(HttpMethod.Post, $"/admin/drafts?date={date:yyyy-MM-dd}"));
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<AdminGridDraftDto>(Json))!;
    }

    [Test]
    public async Task GenerateWithADraft_SchedulesThatGrid_Once()
    {
        await using var app = new TestApp();
        var today = app.Services.GetRequiredService<IPuzzleClock>().Today;
        // Far enough ahead that the scheduler hasn't filled it.
        var day = today.AddDays(30);
        var draft = await Draft(app, day);

        var generated = await app.CreateClient()
            .SendAsync(Admin(HttpMethod.Post, $"/admin/daily/{day:yyyy-MM-dd}/generate?draftId={draft.DraftId}"));
        await Assert.That(generated.StatusCode).IsEqualTo(HttpStatusCode.Created);
        var puzzle = (await generated.Content.ReadFromJsonAsync<AdminDailyPreviewDto>(Json))!;
        await Assert.That(puzzle.GridId).IsEqualTo(draft.DraftId);
        await Assert.That(puzzle.Columns.Select(c => c.Identity)).IsEquivalentTo(draft.Columns.Select(c => c.Identity));

        // The draft is used up.
        var again = await app.CreateClient().SendAsync(
            Admin(HttpMethod.Post, $"/admin/daily/{day.AddDays(1):yyyy-MM-dd}/generate?draftId={draft.DraftId}"));
        await Assert.That(again.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
    }

    [Test]
    public async Task ReplaceWithADraft_OnAPlayedDay_NeedsForce_AndKeepsTheDraftUntilThen()
    {
        await using var app = new TestApp();
        var today = app.Services.GetRequiredService<IPuzzleClock>().Today;
        var player = app.CreateClient();
        (await player.GetAsync("/DailyAnimeGrid")).EnsureSuccessStatusCode();
        var draft = await Draft(app, today);

        var blocked = await app.CreateClient().SendAsync(
            Admin(HttpMethod.Put, $"/admin/daily/{today:yyyy-MM-dd}/replace?draftId={draft.DraftId}"));
        await Assert.That(blocked.StatusCode).IsEqualTo(HttpStatusCode.Conflict);

        var forced = await app.CreateClient().SendAsync(
            Admin(HttpMethod.Put, $"/admin/daily/{today:yyyy-MM-dd}/replace?force=true&draftId={draft.DraftId}"));
        await Assert.That(forced.StatusCode).IsEqualTo(HttpStatusCode.OK);
        var puzzle = (await forced.Content.ReadFromJsonAsync<AdminDailyPreviewDto>(Json))!;
        await Assert.That(puzzle.GridId).IsEqualTo(draft.DraftId);

        var state = await player.GetFromJsonAsync<GridStateDto>("/DailyAnimeGrid", Json);
        await Assert.That(state!.Columns.Select(c => c.Label)).IsEquivalentTo(draft.Columns.Select(c => c.Label));

        var unknown = await app.CreateClient().SendAsync(
            Admin(HttpMethod.Put, $"/admin/daily/{today:yyyy-MM-dd}/replace?force=true&draftId={Guid.NewGuid()}"));
        await Assert.That(unknown.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
    }
}
