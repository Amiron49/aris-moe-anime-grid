using System.Net;
using System.Net.Http.Json;
using Aris.Moe.Anime.Grid.Dtos;
using static Aris.Moe.Anime.Grid.Tests.AccountApiTests;

namespace Aris.Moe.Anime.Grid.Tests;

public class AdminPlayersApiTests
{
    private static HttpClient WithKey(TestApp app)
    {
        var client = app.CreateClient();
        client.DefaultRequestHeaders.Add("X-Admin-Key", TestApp.AdminKey);
        return client;
    }

    private static async Task<HttpResponseMessage> Claim(HttpClient client, string key)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/admin/claim");
        request.Headers.Add("X-Admin-Key", key);
        return await client.SendAsync(request);
    }

    /// <summary>
    /// A signed-in account that claimed admin with the key, and so needs no key afterwards.
    /// </summary>
    private static async Task<HttpClient> Admin(TestApp app, string name = "Boss")
    {
        var client = Browser(app);
        await Register(client, new FakeAuthenticator(), name);
        await Assert.That((await Claim(client, TestApp.AdminKey)).StatusCode).IsEqualTo(HttpStatusCode.OK);
        return client;
    }

    private static async Task<AdminPlayerListDto> List(HttpClient client, string query = "") =>
        (await client.GetFromJsonAsync<AdminPlayerListDto>("/admin/players" + query, Json))!;

    private static Task<HttpResponseMessage> SetAdmin(HttpClient client, Guid id, bool isAdmin) =>
        client.PutAsJsonAsync($"/admin/players/{id}/admin", new AdminSetAdminRequest(isAdmin), Json);

    [Test]
    public async Task Claim_WithTheKey_MakesTheSignedInAccountAnAdmin()
    {
        await using var app = new TestApp();
        var client = Browser(app);
        await Register(client, new FakeAuthenticator(), "Mir");

        await Assert.That((await Claim(client, "wrong")).StatusCode).IsEqualTo(HttpStatusCode.Forbidden);
        await Assert.That((await client.GetAsync("/admin/stats")).StatusCode).IsEqualTo(HttpStatusCode.Forbidden);

        var claimed = await Claim(client, TestApp.AdminKey);
        await Assert.That(claimed.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That((await claimed.Content.ReadFromJsonAsync<AccountDto>(Json))!.IsAdmin).IsTrue();
        // The cookie now carries the role; no key needed.
        await Assert.That((await client.GetAsync("/admin/stats")).StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That((await client.GetAsync("/admin/daily")).StatusCode).IsEqualTo(HttpStatusCode.OK);
    }

    [Test]
    public async Task Claim_NeedsAnAccount()
    {
        await using var app = new TestApp();
        var guest = Browser(app);
        await guest.GetAsync("/DailyAnimeGrid");
        await Assert.That((await Claim(guest, TestApp.AdminKey)).StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
    }

    [Test]
    public async Task Stats_CountPlayersAndTodaysGrid()
    {
        await using var app = new TestApp();
        await GiveUp(Browser(app));
        await Browser(app).GetAsync("/DailyAnimeGrid");
        await Register(Browser(app), new FakeAuthenticator(), "Mei");

        var stats = (await WithKey(app).GetFromJsonAsync<AdminStatsDto>("/admin/stats", Json))!;

        await Assert.That(stats.Players).IsEqualTo(3);
        await Assert.That(stats.Accounts).IsEqualTo(1);
        await Assert.That(stats.Guests).IsEqualTo(2);
        await Assert.That(stats.Active7Days).IsEqualTo(3);
        await Assert.That(stats.NewAccounts7Days).IsEqualTo(1);
        await Assert.That(stats.GridsPlayed).IsEqualTo(2);
        await Assert.That(stats.AnimeCount).IsEqualTo(600);
        await Assert.That(stats.ScheduledUntil).IsNotNull();
        var today = stats.Days[0];
        await Assert.That(today.Date).IsEqualTo(stats.Today);
        await Assert.That(today.Stats.Players).IsEqualTo(2);
        await Assert.That(today.Stats.GaveUp).IsEqualTo(1);
    }

    [Test]
    public async Task Players_AreFilteredAndSearched()
    {
        await using var app = new TestApp();
        var admin = await Admin(app);
        await Register(Browser(app), new FakeAuthenticator(), "Mei");
        await Register(Browser(app), new FakeAuthenticator(), "Ren");
        await GiveUp(Browser(app));

        var accounts = await List(admin);
        await Assert.That(accounts.Total).IsEqualTo(3);
        await Assert.That(accounts.Players.Select(p => p.DisplayName)).Contains("Mei");
        await Assert.That(accounts.Players.Single(p => p.DisplayName == "Boss").IsMe).IsTrue();
        await Assert.That(accounts.Players.Single(p => p.DisplayName == "Mei").Passkeys).IsEqualTo(1);

        var search = await List(admin, "?q=me");
        await Assert.That(search.Players.Select(p => p.DisplayName)).IsEquivalentTo(["Mei"]);

        var guests = await List(admin, "?filter=Guests");
        await Assert.That(guests.Total).IsEqualTo(1);
        await Assert.That(guests.Players[0].HasAccount).IsFalse();
        await Assert.That(guests.Players[0].GridsPlayed).IsEqualTo(1);

        var byId = await List(admin, $"?filter=All&q={guests.Players[0].Id}");
        await Assert.That(byId.Total).IsEqualTo(1);

        var admins = await List(admin, "?filter=Admins");
        await Assert.That(admins.Players.Select(p => p.DisplayName)).IsEquivalentTo(["Boss"]);

        var paged = await List(admin, "?filter=All&pageSize=2&page=2");
        await Assert.That(paged.Total).IsEqualTo(4);
        await Assert.That(paged.Players.Length).IsEqualTo(2);
    }

    [Test]
    public async Task Promoting_AndDemoting_TakeEffectWithoutSigningInAgain()
    {
        await using var app = new TestApp();
        var admin = await Admin(app);
        var ren = Browser(app);
        await Register(ren, new FakeAuthenticator(), "Ren");
        await Assert.That((await ren.GetAsync("/admin/stats")).StatusCode).IsEqualTo(HttpStatusCode.Forbidden);
        var renId = (await List(admin, "?q=Ren")).Players[0].Id;

        var promoted = await SetAdmin(admin, renId, true);
        await Assert.That(promoted.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That((await promoted.Content.ReadFromJsonAsync<AdminPlayerDto>(Json))!.IsAdmin).IsTrue();
        await Assert.That((await ren.GetAsync("/admin/stats")).StatusCode).IsEqualTo(HttpStatusCode.OK);

        await Assert.That((await SetAdmin(admin, renId, false)).StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That((await ren.GetAsync("/admin/stats")).StatusCode).IsEqualTo(HttpStatusCode.Forbidden);
    }

    [Test]
    public async Task Admins_CantDemoteThemselves_AndGuestsCantBeAdmins()
    {
        await using var app = new TestApp();
        var admin = await Admin(app);
        await GiveUp(Browser(app));
        var players = await List(admin, "?filter=All");
        var me = players.Players.Single(p => p.IsMe).Id;
        var guest = players.Players.Single(p => !p.HasAccount).Id;

        await Assert.That((await SetAdmin(admin, me, false)).StatusCode).IsEqualTo(HttpStatusCode.Conflict);
        await Assert.That((await SetAdmin(admin, guest, true)).StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
        await Assert.That((await SetAdmin(admin, Guid.NewGuid(), true)).StatusCode).IsEqualTo(HttpStatusCode.NotFound);
    }

    [Test]
    public async Task Deleting_RemovesThePlayerButNotYourself()
    {
        await using var app = new TestApp();
        var admin = await Admin(app);
        var ren = Browser(app);
        await Register(ren, new FakeAuthenticator(), "Ren");
        await GiveUp(ren);
        var players = await List(admin);
        var renId = players.Players.Single(p => p.DisplayName == "Ren").Id;
        var me = players.Players.Single(p => p.IsMe).Id;

        await Assert.That((await admin.DeleteAsync($"/admin/players/{renId}")).StatusCode).IsEqualTo(HttpStatusCode.NoContent);
        await Assert.That((await admin.GetAsync($"/admin/players/{renId}")).StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        await Assert.That((await List(admin)).Total).IsEqualTo(1);
        await Assert.That((await admin.DeleteAsync($"/admin/players/{me}")).StatusCode).IsEqualTo(HttpStatusCode.Conflict);
    }

    [Test]
    public async Task DailyGrids_ShowHowTheyWerePlayed()
    {
        await using var app = new TestApp();
        await GiveUp(Browser(app));
        var schedule = (await WithKey(app).GetFromJsonAsync<AdminDailyPreviewDto[]>("/admin/daily", Json))!;

        await Assert.That(schedule[0].Stats.Players).IsEqualTo(1);
        await Assert.That(schedule[0].Stats.GaveUp).IsEqualTo(1);
        await Assert.That(schedule.Skip(1).All(s => s.Stats.Players == 0)).IsTrue();
    }
}
