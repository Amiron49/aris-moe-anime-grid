using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Aris.Moe.Anime.Grid.Core;
using Aris.Moe.Anime.Grid.Core.Daily;
using Aris.Moe.Anime.Grid.Core.Grid;
using Aris.Moe.Anime.Grid.Dtos;
using Microsoft.Extensions.DependencyInjection;

namespace Aris.Moe.Anime.Grid.Tests;

public class GameplayApiTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private static async Task<(GridDefinition Grid, IAnimeSearch Search)> TodaysGrid(TestApp app)
    {
        using var scope = app.Services.CreateScope();
        var today = scope.ServiceProvider.GetRequiredService<IPuzzleClock>().Today;
        var grid = await scope.ServiceProvider.GetRequiredService<IDailyPuzzleService>().GetForDate(today);
        return (grid!, scope.ServiceProvider.GetRequiredService<IAnimeSearch>());
    }

    private static async Task<int[]> Answers(GridDefinition grid, IAnimeSearch search, int index)
    {
        var (column, row) = grid.GetByIndex((uint)index)!.Value;
        return (await search.Matches(column, row)).Select(a => a.Id).ToArray();
    }

    private static async Task<SetCellResponse> Guess(HttpClient client, int index, int animeId)
    {
        var response = await client.PostAsJsonAsync("/DailyAnimeGrid/SetCell", new SetCellRequest(index, animeId, null), Json);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<SetCellResponse>(Json))!;
    }

    [Test]
    public async Task UpcomingAnime_IsNotOfferedOrAccepted()
    {
        await using var app = new TestApp();
        var client = app.CreateClient();
        await client.GetAsync("/DailyAnimeGrid");

        var found = await client.GetFromJsonAsync<AnimeSearchResultDto[]>("/anime/search?q=Brand New Upcoming", Json);
        await Assert.That(found!.Select(a => a.Id)).DoesNotContain(TestApp.UpcomingAnimeId);

        var guess = await Guess(client, 0, TestApp.UpcomingAnimeId);
        await Assert.That(guess.Success).IsFalse();
        await Assert.That(guess.Counted).IsFalse();
        await Assert.That(guess.ErrorMessage).IsEqualTo("That anime is too new to count yet.");
        await Assert.That(guess.Grid.GuessCount).IsEqualTo(0);
    }

    [Test]
    public async Task EveryCell_SaysHowManyAnimeFit_WithoutSayingWhich()
    {
        await using var app = new TestApp();
        var client = app.CreateClient();
        var state = await client.GetFromJsonAsync<GridStateDto>("/DailyAnimeGrid", Json);
        var (grid, search) = await TodaysGrid(app);

        for (var i = 0; i < 9; i++)
        {
            var expected = (await Answers(grid, search, i)).Length;
            await Assert.That(state!.Cells[i].PossibleMatches).IsEqualTo(expected);
            await Assert.That(expected).IsGreaterThan(0);
        }

        // Still there once a cell is filled.
        var answer = (await Answers(grid, search, 4))[0];
        var after = await Guess(client, 4, answer);
        await Assert.That(after.Grid.Cells[4].PossibleMatches).IsEqualTo(state!.Cells[4].PossibleMatches);
    }

    [Test]
    public async Task FullRound_WrongRightLockedGiveUpReveal()
    {
        await using var app = new TestApp();
        var client = app.CreateClient();

        var state = await client.GetFromJsonAsync<GridStateDto>("/DailyAnimeGrid", Json);
        await Assert.That(state!.Size).IsEqualTo(3);
        await Assert.That(state.Cells.Length).IsEqualTo(9);
        await Assert.That(state.Columns[0].Label).IsNotEmpty();
        await Assert.That(state.Columns[0].Description).IsNotEmpty();

        // Reveal is closed until the grid is finished.
        var early = await client.GetAsync("/DailyAnimeGrid/Reveal");
        await Assert.That(early.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);

        var (grid, search) = await TodaysGrid(app);
        var right = await Answers(grid, search, 0);
        var wrong = Enumerable.Range(1, 600).First(id => !right.Contains(id));

        var wrongGuess = await Guess(client, 0, wrong);
        await Assert.That(wrongGuess.Success).IsFalse();
        await Assert.That(wrongGuess.Counted).IsTrue();
        await Assert.That(wrongGuess.ErrorMessage).IsNotNull();
        await Assert.That(wrongGuess.Grid.GuessCount).IsEqualTo(1);

        var rightGuess = await Guess(client, 0, right[0]);
        await Assert.That(rightGuess.Success).IsTrue();
        await Assert.That(rightGuess.Grid.Cells[0].Anime!.Id).IsEqualTo(right[0]);
        await Assert.That(rightGuess.Grid.Cells[0].Score).IsNotNull();
        await Assert.That(rightGuess.Grid.Cells[0].Tier).IsNotNull();
        await Assert.That(rightGuess.Grid.GuessCount).IsEqualTo(2);

        var locked = await Guess(client, 0, right[1]);
        await Assert.That(locked.Success).IsFalse();
        await Assert.That(locked.Counted).IsFalse();
        await Assert.That(locked.Grid.Cells[0].Anime!.Id).IsEqualTo(right[0]);

        var unknown = await Guess(client, 1, 999_999);
        await Assert.That(unknown.Counted).IsFalse();

        var giveUp = await client.PostAsJsonAsync("/DailyAnimeGrid/GiveUp", new GiveUpRequest(null), Json);
        var finished = (await giveUp.Content.ReadFromJsonAsync<GridStateDto>(Json))!;
        await Assert.That(finished.IsFinished).IsTrue();
        await Assert.That(finished.GaveUp).IsTrue();
        await Assert.That(finished.TotalScore).IsEqualTo(rightGuess.Grid.Cells[0].Score!.Value);

        var reveal = await client.GetFromJsonAsync<RevealDto>("/DailyAnimeGrid/Reveal", Json);
        await Assert.That(reveal!.Cells.Length).IsEqualTo(9);
        await Assert.That(reveal.Cells[0].PossibleMatches).IsEqualTo(right.Length);
        await Assert.That(reveal.Cells[0].Examples).IsNotEmpty();
        foreach (var cell in reveal.Cells)
        {
            // 3 best-known (worst) then 2 most obscure (best), or every answer when there are only a few.
            var expected = cell.PossibleMatches > 5
                ? new[] { false, false, false, true, true }
                : Enumerable.Repeat(false, cell.PossibleMatches).ToArray();
            await Assert.That(string.Join(",", cell.Examples.Select(e => e.Obscure))).IsEqualTo(string.Join(",", expected));
        }

        // Same player, same grid on reload.
        var reloaded = await client.GetFromJsonAsync<GridStateDto>("/DailyAnimeGrid", Json);
        await Assert.That(reloaded!.GuessCount).IsEqualTo(2);
        await Assert.That(reloaded.IsFinished).IsTrue();
    }

    [Test]
    public async Task GridState_NeverLeaksTagsOrStudios()
    {
        await using var app = new TestApp();
        var client = app.CreateClient();
        var (grid, search) = await TodaysGrid(app);
        var right = await Answers(grid, search, 0);
        await Guess(client, 0, right[0]);

        var raw = await client.GetStringAsync("/DailyAnimeGrid");

        await Assert.That(raw).DoesNotContain("studio a");
        await Assert.That(raw).DoesNotContain("studios");
        await Assert.That(raw).DoesNotContain("\"tags\"");
    }

    [Test]
    public async Task PlayersDontSeeEachOthersGrids()
    {
        await using var app = new TestApp();
        var alice = app.CreateClient();
        var bob = app.CreateClient();
        var (grid, search) = await TodaysGrid(app);
        await Guess(alice, 0, (await Answers(grid, search, 0))[0]);

        var bobsState = await bob.GetFromJsonAsync<GridStateDto>("/DailyAnimeGrid", Json);

        await Assert.That(bobsState!.Cells[0].Anime).IsNull();
        await Assert.That(bobsState.GuessCount).IsEqualTo(0);
    }

    [Test]
    public async Task FutureDates_AreBlockedForPlayers_OpenForAdmins()
    {
        await using var app = new TestApp();
        var client = app.CreateClient();
        var tomorrow = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1).ToString("yyyy-MM-dd");

        var blocked = await client.GetAsync($"/DailyAnimeGrid?date={tomorrow}");
        await Assert.That(blocked.StatusCode).IsEqualTo(HttpStatusCode.NotFound);

        var request = new HttpRequestMessage(HttpMethod.Get, $"/admin/daily/{tomorrow}");
        request.Headers.Add("X-Admin-Key", TestApp.AdminKey);
        // The scheduler may not have run yet in this test, so generate first if needed.
        var generate = new HttpRequestMessage(HttpMethod.Post, $"/admin/daily/{tomorrow}/generate");
        generate.Headers.Add("X-Admin-Key", TestApp.AdminKey);
        await client.SendAsync(generate);

        var preview = await client.SendAsync(request);
        await Assert.That(preview.StatusCode).IsEqualTo(HttpStatusCode.OK);
    }

    [Test]
    public async Task Search_ReturnsOnlyTitleCoverYear_AndClampsMax()
    {
        await using var app = new TestApp();
        var client = app.CreateClient();

        var raw = await client.GetStringAsync("/anime/search?q=test%20anime&max=50");
        var results = JsonSerializer.Deserialize<AnimeSearchResultDto[]>(raw, Json)!;

        await Assert.That(results.Length).IsEqualTo(20);
        using var doc = JsonDocument.Parse(raw);
        var properties = doc.RootElement[0].EnumerateObject().Select(p => p.Name).ToArray();
        await Assert.That(properties).IsEquivalentTo(["id", "title", "coverUrl", "year"]);

        var empty = await client.GetFromJsonAsync<AnimeSearchResultDto[]>("/anime/search?q=t", Json);
        await Assert.That(empty!).IsEmpty();
    }

    [Test]
    public async Task Search_HidesYear_ExactlyWhenGridIsDateRelated()
    {
        await using var app = new TestApp();
        var client = app.CreateClient();
        var (grid, _) = await TodaysGrid(app);

        var results = await client.GetFromJsonAsync<AnimeSearchResultDto[]>("/anime/search?q=test%20anime%2012", Json);

        await Assert.That(results!).IsNotEmpty();
        if (grid.IsDateRelated)
            await Assert.That(results!.All(r => r.Year == null)).IsTrue();
        else
            await Assert.That(results!.All(r => r.Year != null)).IsTrue();
    }
}
