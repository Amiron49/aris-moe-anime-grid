using System.Net;
using System.Net.Http.Json;
using Aris.Moe.Anime.Grid.Dtos;
using static Aris.Moe.Anime.Grid.Tests.AccountApiTests;

namespace Aris.Moe.Anime.Grid.Tests;

public class AdminAnimeApiTests
{
    private static HttpClient WithKey(TestApp app)
    {
        var client = app.CreateClient();
        client.DefaultRequestHeaders.Add("X-Admin-Key", TestApp.AdminKey);
        return client;
    }

    private static async Task<AdminAnimeSearchResultDto[]> Search(HttpClient client, string q) =>
        (await client.GetFromJsonAsync<AdminAnimeSearchResultDto[]>($"/admin/anime?q={Uri.EscapeDataString(q)}", Json))!;

    private static async Task<AdminAnimeDto> Inspect(HttpClient client, int id) =>
        (await client.GetFromJsonAsync<AdminAnimeDto>($"/admin/anime/{id}", Json))!;

    [Test]
    public async Task NeedsAnAdmin()
    {
        await using var app = new TestApp();
        var player = Browser(app);
        await player.GetAsync("/DailyAnimeGrid");

        await Assert.That((await player.GetAsync("/admin/anime?q=test")).StatusCode).IsNotEqualTo(HttpStatusCode.OK);
        await Assert.That((await player.GetAsync("/admin/anime/12")).StatusCode).IsNotEqualTo(HttpStatusCode.OK);
    }

    [Test]
    public async Task Search_FindsByTitleIdAndLink_IncludingUnplayableAnime()
    {
        await using var app = new TestApp();
        var admin = WithKey(app);

        var byTitle = await Search(admin, "test anime 12");
        await Assert.That(byTitle[0].Id).IsEqualTo(12);
        await Assert.That(byTitle[0].Playable).IsTrue();

        await Assert.That((await Search(admin, "Synonym 345")).Select(a => a.Id)).Contains(345);
        await Assert.That((await Search(admin, "345")).Single().Id).IsEqualTo(345);
        await Assert.That((await Search(admin, "https://myanimelist.net/anime/77/whatever")).Single().Id).IsEqualTo(77);

        var upcoming = await Search(admin, "brand new upcoming");
        await Assert.That(upcoming.Single().Id).IsEqualTo(TestApp.UpcomingAnimeId);
        await Assert.That(upcoming.Single().Playable).IsFalse();
    }

    [Test]
    public async Task Inspect_ShowsDataAndTheCluesItSatisfies()
    {
        await using var app = new TestApp();
        var anime = await Inspect(WithKey(app), 12);

        await Assert.That(anime.Title).IsEqualTo("Test Anime 12");
        await Assert.That(anime.MalId).IsEqualTo(12);
        await Assert.That(anime.AniListId).IsEqualTo(12);
        await Assert.That(anime.Synonyms).Contains("Synonym 12");
        await Assert.That(anime.Format).IsEqualTo("Movie"); // every third test anime is a movie
        await Assert.That(anime.Episodes).IsEqualTo(12);
        await Assert.That(anime.Year).IsEqualTo(2002);
        await Assert.That(anime.Status).IsEqualTo("Finished");
        await Assert.That(anime.Playable).IsTrue();
        await Assert.That(anime.NotPlayableReason).IsNull();
        await Assert.That(anime.RatingRank).IsNotNull();
        await Assert.That(anime.TitleTraits).Contains("HasNumber");
        await Assert.That(anime.TitleFirstLetter).IsEqualTo("T");
        await Assert.That(anime.Rarity.Source).IsEqualTo("Local estimate");
        await Assert.That(anime.Rarity.CellScore).IsBetween(25, 75);

        // "drama" is a usable tag clue; "based on a manga" is excluded from tags but makes the BasedOn clue.
        await Assert.That(anime.Tags.Single(t => t.Name == "drama").IsClue).IsTrue();
        var manga = anime.Tags.Single(t => t.Name == "based on a manga");
        await Assert.That(manga.IsClue).IsFalse();
        await Assert.That(manga.Note).IsNotNull();

        var identities = anime.Clues.Select(c => c.Identity.ToLowerInvariant()).ToArray();
        await Assert.That(identities).Contains("tag:drama");
        await Assert.That(identities).Contains("basedon:manga");
        await Assert.That(identities).Contains("releasedecade:2000");
        await Assert.That(anime.Clues.All(c => c.PlayableMatches > 0)).IsTrue();
        // Title clues are turned off in the test settings, so they show weight 0.
        await Assert.That(anime.Clues.Single(c => c.Type == "TitleTrait").TypeWeight).IsEqualTo(0);
    }

    [Test]
    public async Task Inspect_ExplainsWhyAnAnimeIsNotPlayable()
    {
        await using var app = new TestApp();
        var admin = WithKey(app);

        var upcoming = await Inspect(admin, TestApp.UpcomingAnimeId);
        await Assert.That(upcoming.Playable).IsFalse();
        await Assert.That(upcoming.NotPlayableReason).IsEqualTo("Hasn't aired yet.");
        await Assert.That(upcoming.RatingRank).IsNull();

        await Assert.That((await admin.GetAsync("/admin/anime/999999")).StatusCode).IsEqualTo(HttpStatusCode.NotFound);
    }
}
