using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Aris.Moe.Anime.Grid.Core;
using Aris.Moe.Anime.Grid.Core.Daily;
using Aris.Moe.Anime.Grid.Core.Grid;
using Aris.Moe.Anime.Grid.Dtos;
using Aris.Moe.Anime.Grid.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Aris.Moe.Anime.Grid.Tests;

public class SharedResultApiTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    /// <summary>
    /// Fills cell 0 with a right answer and gives up. Returns the finished state and the anime's title.
    /// </summary>
    private static async Task<(GridStateDto State, string Title)> PlayOneCellAndGiveUp(TestApp app, HttpClient client)
    {
        int answer;
        using (var scope = app.Services.CreateScope())
        {
            var today = scope.ServiceProvider.GetRequiredService<IPuzzleClock>().Today;
            var grid = await scope.ServiceProvider.GetRequiredService<IDailyPuzzleService>().GetForDate(today);
            var (column, row) = grid!.GetByIndex(0)!.Value;
            answer = (await scope.ServiceProvider.GetRequiredService<IAnimeSearch>().Matches(column, row)).First().Id;
        }

        var guess = await client.PostAsJsonAsync("/DailyAnimeGrid/SetCell", new SetCellRequest(0, answer, null), Json);
        var title = (await guess.Content.ReadFromJsonAsync<SetCellResponse>(Json))!.Grid.Cells[0].Anime!.Title;
        var giveUp = await client.PostAsJsonAsync("/DailyAnimeGrid/GiveUp", new GiveUpRequest(null), Json);
        return ((await giveUp.Content.ReadFromJsonAsync<GridStateDto>(Json))!, title);
    }

    [Test]
    public async Task ShareId_OnlyOnceTheGridIsFinished()
    {
        await using var app = new TestApp();
        var client = app.CreateClient();

        var start = await client.GetFromJsonAsync<GridStateDto>("/DailyAnimeGrid", Json);
        await Assert.That(start!.ShareId).IsNull();

        var (finished, _) = await PlayOneCellAndGiveUp(app, client);
        await Assert.That(finished.ShareId).IsNotNull();
        await Assert.That(finished.ShareId!.Length).IsEqualTo(22);
    }

    [Test]
    public async Task SomeoneElse_SeesScoreAndRarity_ButNoAnime()
    {
        await using var app = new TestApp();
        var player = app.CreateClient();
        var (finished, title) = await PlayOneCellAndGiveUp(app, player);

        var stranger = app.CreateClient();
        var response = await stranger.GetAsync($"/shared/{finished.ShareId}");
        var body = await response.Content.ReadAsStringAsync();
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(body).DoesNotContain(title);
        await Assert.That(body).DoesNotContain("coverUrl\":\"");

        var shared = JsonSerializer.Deserialize<SharedResultDto>(body, Json)!;
        await Assert.That(shared.Revealed).IsFalse();
        await Assert.That(shared.IsMine).IsFalse();
        await Assert.That(shared.CanPlay).IsTrue();
        await Assert.That(shared.TotalScore).IsEqualTo(finished.TotalScore);
        await Assert.That(shared.GaveUp).IsTrue();
        await Assert.That(shared.PlayerName).IsNull();
        await Assert.That(shared.Cells[0].Tier).IsEqualTo(finished.Cells[0].Tier);
        await Assert.That(shared.Cells[0].Anime).IsNull();
        await Assert.That(shared.Cells[1].Tier).IsNull();
    }

    [Test]
    public async Task ThePlayer_AndAnyoneWhoFinishedThatDay_SeeTheAnime()
    {
        await using var app = new TestApp();
        var player = app.CreateClient();
        var (finished, title) = await PlayOneCellAndGiveUp(app, player);

        var own = await player.GetFromJsonAsync<SharedResultDto>($"/shared/{finished.ShareId}", Json);
        await Assert.That(own!.IsMine).IsTrue();
        await Assert.That(own.Cells[0].Anime!.Title).IsEqualTo(title);

        var other = app.CreateClient();
        await other.PostAsJsonAsync("/DailyAnimeGrid/GiveUp", new GiveUpRequest(null), Json);
        var theirs = await other.GetFromJsonAsync<SharedResultDto>($"/shared/{finished.ShareId}", Json);
        await Assert.That(theirs!.Revealed).IsTrue();
        await Assert.That(theirs.CanPlay).IsFalse();
        await Assert.That(theirs.Cells[0].Anime!.Title).IsEqualTo(title);
    }

    [Test]
    public async Task UnfinishedOrMadeUpLinks_AreNotFound()
    {
        await using var app = new TestApp();
        var client = app.CreateClient();
        await client.GetFromJsonAsync<GridStateDto>("/DailyAnimeGrid", Json);

        await Assert.That((await client.GetAsync("/shared/not-a-share-id")).StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        var random = ShareIds.Encode(Guid.NewGuid());
        await Assert.That((await client.GetAsync($"/shared/{random}")).StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        await Assert.That((await client.GetAsync($"/shared/{random}/image.png")).StatusCode).IsEqualTo(HttpStatusCode.NotFound);
    }

    [Test]
    public async Task Page_HasASpoilerFreeLinkPreview()
    {
        await using var app = new TestApp();
        var player = app.CreateClient();
        var (finished, title) = await PlayOneCellAndGiveUp(app, player);

        var html = await app.CreateClient().GetStringAsync($"/r/{finished.ShareId}");
        await Assert.That(html).Contains("property=\"og:title\" content=\"Someone played Anime Grid");
        await Assert.That(html).Contains($"/shared/{finished.ShareId}/image.png");
        await Assert.That(html).Contains("twitter:card");
        await Assert.That(html).DoesNotContain(title);

        var image = await app.CreateClient().GetAsync($"/shared/{finished.ShareId}/image.png");
        await Assert.That(image.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(image.Content.Headers.ContentType!.MediaType).IsEqualTo("image/png");
    }

    [Test]
    public async Task Preview_ReplacesTheSiteTags_AndEscapesNames()
    {
        const string index = """
            <html><head><title>Anime Grid</title>
            <meta name="description" content="site">
            <meta property="og:title" content="site"><meta name="twitter:title" content="site">
            </head><body></body></html>
            """;

        var html = Controllers.SharedResultController.WithPreview(index, "<script>x</script> finished", "d", "u", "i");
        await Assert.That(html).DoesNotContain("<script>");
        await Assert.That(html).DoesNotContain("content=\"site\"");
        await Assert.That(html.Split("og:title").Length).IsEqualTo(2);
        await Assert.That(html).Contains("&lt;script&gt;");
    }

    [Test]
    public async Task ShareIds_RoundTrip()
    {
        var id = Guid.NewGuid();
        await Assert.That(ShareIds.Decode(ShareIds.Encode(id))).IsEqualTo(id);
        await Assert.That(ShareIds.Decode("too-short")).IsNull();
        await Assert.That(ShareIds.Decode("!!!!!!!!!!!!!!!!!!!!!!")).IsNull();
    }
}

public class VersionApiTests
{
    [Test]
    public async Task SaysWhichReleaseIsRunning()
    {
        await using var app = new TestApp();
        var version = await app.CreateClient().GetFromJsonAsync<VersionDto>("/meta/version");
        await Assert.That(version!.Version).IsEqualTo("dev");
    }
}
