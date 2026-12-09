using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Aris.Moe.Anime.Grid.Core.Anime;
using Aris.Moe.Anime.Grid.DataAccess;
using Aris.Moe.Anime.Grid.Dtos;
using Aris.Moe.Anime.Grid.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Aris.Moe.Anime.Grid.Tests;

public class AccountApiTests
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    /// <summary>
    /// A client that sends an Origin header like a browser; passkey checks compare it with the signed origin.
    /// </summary>
    internal static HttpClient Browser(TestApp app)
    {
        var client = app.CreateClient();
        client.DefaultRequestHeaders.Add("Origin", "http://localhost");
        return client;
    }

    internal static async Task<AccountDto> Register(HttpClient client, FakeAuthenticator authenticator, string? displayName)
    {
        var options = await client.PostAsJsonAsync("/auth/passkey/creation-options", new PasskeyCreationRequest(displayName), Json);
        await Assert.That(options.StatusCode).IsEqualTo(HttpStatusCode.OK);

        var credential = authenticator.Create(await options.Content.ReadAsStringAsync());
        var response = await client.PostAsJsonAsync("/auth/passkey/register", new PasskeyRegisterRequest(credential, displayName), Json);
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<AccountDto>(Json))!;
    }

    private static async Task<HttpResponseMessage> Login(HttpClient client, FakeAuthenticator authenticator)
    {
        var options = await client.PostAsync("/auth/passkey/request-options", null);
        var credential = authenticator.Get(await options.Content.ReadAsStringAsync());
        return await client.PostAsJsonAsync("/auth/passkey/login", new PasskeyLoginRequest(credential), Json);
    }

    internal static async Task GiveUp(HttpClient client)
    {
        await client.GetAsync("/DailyAnimeGrid");
        await client.PostAsJsonAsync("/DailyAnimeGrid/GiveUp", new GiveUpRequest(null), Json);
    }

    private static Task<PlayerStatsDto?> Stats(HttpClient client) =>
        client.GetFromJsonAsync<PlayerStatsDto>("/players/me/stats", Json);

    [Test]
    public async Task Register_CreatesAnAccountForTheCurrentPlayer()
    {
        await using var app = new TestApp();
        var client = Browser(app);
        await GiveUp(client);

        var anonymous = await client.GetFromJsonAsync<AccountDto>("/players/me/account", Json);
        await Assert.That(anonymous!.SignedIn).IsFalse();

        var account = await Register(client, new FakeAuthenticator(), "  Aris  ");

        await Assert.That(account.SignedIn).IsTrue();
        await Assert.That(account.DisplayName).IsEqualTo("Aris");
        await Assert.That(account.Passkeys.Length).IsEqualTo(1);
        // Same player: the grid played before signing up is still there.
        await Assert.That((await Stats(client))!.Played).IsEqualTo(1);
    }

    [Test]
    public async Task Register_NeedsAValidFreeDisplayName()
    {
        await using var app = new TestApp();
        var first = Browser(app);
        await Register(first, new FakeAuthenticator(), "Taken");

        var client = Browser(app);
        foreach (var name in new string?[] { null, "ab", "<script>", "taken" })
        {
            var response = await client.PostAsJsonAsync("/auth/passkey/creation-options", new PasskeyCreationRequest(name), Json);
            await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
        }
    }

    [Test]
    public async Task Login_OnAnotherDevice_MergesTheAnonymousProgress()
    {
        await using var app = new TestApp();
        var authenticator = new FakeAuthenticator();
        var phone = Browser(app);
        await Register(phone, authenticator, "Aris");

        var laptop = Browser(app);
        await GiveUp(laptop);
        var response = await Login(laptop, authenticator);
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        var result = await response.Content.ReadFromJsonAsync<SignInResultDto>(Json);

        await Assert.That(result!.MergedGrids).IsEqualTo(1);
        await Assert.That(result.Account.DisplayName).IsEqualTo("Aris");
        await Assert.That((await Stats(laptop))!.Finished).IsEqualTo(1);
        await Assert.That((await Stats(phone))!.Finished).IsEqualTo(1);

        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GridDbContext>();
        await Assert.That(await db.Players.CountAsync()).IsEqualTo(1);
    }

    [Test]
    public async Task Login_KeepsTheFinishedGridWhenBothPlayedTheSamePuzzle()
    {
        await using var app = new TestApp();
        var authenticator = new FakeAuthenticator();
        var phone = Browser(app);
        await Register(phone, authenticator, "Aris");
        await GiveUp(phone);

        var laptop = Browser(app);
        await laptop.GetAsync("/DailyAnimeGrid"); // started, not finished
        var result = await (await Login(laptop, authenticator)).Content.ReadFromJsonAsync<SignInResultDto>(Json);

        await Assert.That(result!.MergedGrids).IsEqualTo(0);
        var stats = await Stats(laptop);
        await Assert.That(stats!.Played).IsEqualTo(1);
        await Assert.That(stats.Finished).IsEqualTo(1);
    }

    private static async Task<AccountDto> SetTitleLanguage(HttpClient client, TitleLanguage language)
    {
        var response = await client.PutAsJsonAsync("/players/me/account/title-language", new TitleLanguageRequest(language), Json);
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<AccountDto>(Json))!;
    }

    [Test]
    public async Task TitleLanguage_IsKeptForAnonymousPlayers()
    {
        await using var app = new TestApp();
        var client = Browser(app);

        var fresh = await client.GetFromJsonAsync<AccountDto>("/players/me/account", Json);
        await Assert.That(fresh!.TitleLanguage).IsEqualTo(TitleLanguage.Romaji);

        var set = await SetTitleLanguage(client, TitleLanguage.Japanese);
        await Assert.That(set.SignedIn).IsFalse();
        await Assert.That(set.TitleLanguage).IsEqualTo(TitleLanguage.Japanese);

        var again = await client.GetFromJsonAsync<AccountDto>("/players/me/account", Json);
        await Assert.That(again!.TitleLanguage).IsEqualTo(TitleLanguage.Japanese);
    }

    [Test]
    public async Task TitleLanguage_OfTheDevice_CarriesOverOnlyIfTheAccountHasNone()
    {
        await using var app = new TestApp();
        var authenticator = new FakeAuthenticator();
        await Register(Browser(app), authenticator, "Aris");

        var laptop = Browser(app);
        await SetTitleLanguage(laptop, TitleLanguage.English);
        var first = await (await Login(laptop, authenticator)).Content.ReadFromJsonAsync<SignInResultDto>(Json);
        await Assert.That(first!.Account.TitleLanguage).IsEqualTo(TitleLanguage.English);

        var tablet = Browser(app);
        await SetTitleLanguage(tablet, TitleLanguage.Japanese);
        var second = await (await Login(tablet, authenticator)).Content.ReadFromJsonAsync<SignInResultDto>(Json);
        await Assert.That(second!.Account.TitleLanguage).IsEqualTo(TitleLanguage.English);
    }

    [Test]
    public async Task Login_WithAnUnknownPasskey_Fails()
    {
        await using var app = new TestApp();
        var response = await Login(Browser(app), new FakeAuthenticator());
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
    }

    [Test]
    public async Task Logout_StartsAFreshAnonymousPlayer()
    {
        await using var app = new TestApp();
        var client = Browser(app);
        await Register(client, new FakeAuthenticator(), "Aris");
        await GiveUp(client);

        await client.PostAsync("/auth/logout", null);

        var account = await client.GetFromJsonAsync<AccountDto>("/players/me/account", Json);
        await Assert.That(account!.SignedIn).IsFalse();
        await Assert.That((await Stats(client))!.Played).IsEqualTo(0);
    }

    [Test]
    public async Task DisplayName_CanBeChangedButNotToATakenName()
    {
        await using var app = new TestApp();
        await Register(Browser(app), new FakeAuthenticator(), "Someone");
        var client = Browser(app);
        await Register(client, new FakeAuthenticator(), "Aris");

        var taken = await client.PutAsJsonAsync("/players/me/account/display-name", new DisplayNameRequest("SOMEONE"), Json);
        await Assert.That(taken.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);

        var ok = await client.PutAsJsonAsync("/players/me/account/display-name", new DisplayNameRequest("Aris 2"), Json);
        var account = await ok.Content.ReadFromJsonAsync<AccountDto>(Json);
        await Assert.That(account!.DisplayName).IsEqualTo("Aris 2");

        var anonymous = await Browser(app).PutAsJsonAsync("/players/me/account/display-name", new DisplayNameRequest("Nobody"), Json);
        await Assert.That(anonymous.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task Passkeys_TheLastOneCantBeRemoved()
    {
        await using var app = new TestApp();
        var client = Browser(app);
        var first = new FakeAuthenticator();
        await Register(client, first, "Aris");

        var refused = await client.DeleteAsync($"/players/me/account/passkeys/{first.CredentialId}");
        await Assert.That(refused.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);

        var second = new FakeAuthenticator();
        var account = await Register(client, second, null);
        await Assert.That(account.Passkeys.Length).IsEqualTo(2);

        var removed = await client.DeleteAsync($"/players/me/account/passkeys/{first.CredentialId}");
        await Assert.That(removed.StatusCode).IsEqualTo(HttpStatusCode.OK);

        // The removed passkey no longer signs in; the other one does.
        await Assert.That((await Login(Browser(app), first)).StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
        await Assert.That((await Login(Browser(app), second)).StatusCode).IsEqualTo(HttpStatusCode.OK);
    }

    [Test]
    public async Task Admins_ReachAdminEndpointsWithoutTheKey()
    {
        await using var app = new TestApp(adminKey: null);
        var authenticator = new FakeAuthenticator();
        var client = Browser(app);
        var account = await Register(client, authenticator, "Admin");
        await Assert.That(account.IsAdmin).IsFalse();
        await Assert.That((await client.GetAsync("/admin/daily")).StatusCode).IsEqualTo(HttpStatusCode.Forbidden);

        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<GridDbContext>();
            await db.Players.ExecuteUpdateAsync(p => p.SetProperty(x => x.IsAdmin, true));
        }

        // The admin role is given at sign-in.
        var other = Browser(app);
        await Login(other, authenticator);
        await Assert.That((await other.GetAsync("/admin/daily")).StatusCode).IsEqualTo(HttpStatusCode.OK);
    }

    [Test]
    public async Task DeletingThePlayer_DeletesTheAccount()
    {
        await using var app = new TestApp();
        var authenticator = new FakeAuthenticator();
        var client = Browser(app);
        await Register(client, authenticator, "Aris");

        await client.DeleteAsync("/players/me");

        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GridDbContext>();
        await Assert.That(await db.Users.CountAsync()).IsEqualTo(0);
        await Assert.That(await db.UserPasskeys.CountAsync()).IsEqualTo(0);
        await Assert.That((await Login(Browser(app), authenticator)).StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
    }

    [Test]
    public async Task Leaderboard_ListsSignedInPlayersOnly()
    {
        await using var app = new TestApp();
        var client = Browser(app);
        await Register(client, new FakeAuthenticator(), "Aris");
        await GiveUp(client);
        await GiveUp(Browser(app)); // anonymous

        var board = await client.GetFromJsonAsync<LeaderboardDto>("/DailyAnimeGrid/Leaderboard", Json);
        await Assert.That(board!.TotalPlayers).IsEqualTo(1);
        await Assert.That(board.Lines.Single().DisplayName).IsEqualTo("Aris");
        await Assert.That(board.Me!.IsMe).IsTrue();

        var week = await client.GetFromJsonAsync<LeaderboardDto>("/DailyAnimeGrid/Leaderboard?period=Week", Json);
        await Assert.That(week!.From).IsEqualTo(week.To.AddDays(-6));
        await Assert.That(week.Lines.Single().Played).IsEqualTo(1);

        var future = await client.GetAsync($"/DailyAnimeGrid/Leaderboard?date={board.To.AddDays(1):yyyy-MM-dd}");
        await Assert.That(future.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
    }

    [Test]
    public async Task ExternalLogins_AreOffUntilConfigured()
    {
        await using var off = new TestApp();
        var account = await Browser(off).GetFromJsonAsync<AccountDto>("/players/me/account", Json);
        await Assert.That(account!.Providers.Length).IsEqualTo(0);
        await Assert.That((await Browser(off).GetAsync("/auth/external/AniList")).StatusCode).IsEqualTo(HttpStatusCode.NotFound);

        await using var on = new TestApp(settings: new Dictionary<string, string>
        {
            ["Accounts:AniList:ClientId"] = "123",
            ["Accounts:AniList:ClientSecret"] = "secret",
            ["Accounts:MyAnimeList:ClientId"] = "abc",
            ["Accounts:MyAnimeList:ClientSecret"] = "secret"
        });
        var noRedirects = on.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var providers = await noRedirects.GetFromJsonAsync<AccountDto>("/players/me/account", Json);
        await Assert.That(string.Join(",", providers!.Providers)).IsEqualTo("AniList,MyAnimeList");

        var aniList = await noRedirects.GetAsync("/auth/external/AniList");
        await Assert.That(aniList.StatusCode).IsEqualTo(HttpStatusCode.Redirect);
        await Assert.That(aniList.Headers.Location!.ToString()).StartsWith("https://anilist.co/api/v2/oauth/authorize?client_id=123");

        // MyAnimeList only accepts the "plain" PKCE method.
        var mal = await noRedirects.GetAsync("/auth/external/MyAnimeList");
        var location = mal.Headers.Location!.ToString();
        await Assert.That(location).StartsWith("https://myanimelist.net/v1/oauth2/authorize?client_id=abc");
        await Assert.That(location).Contains("code_challenge_method=plain");
    }

    /// <summary>
    /// Stands in for the OAuth round trip: <c>/test/external/{provider}/{subject}</c> finishes a login the way
    /// <c>/auth/external/complete</c> does once AniList or MyAnimeList answered.
    /// </summary>
    private sealed class FakeExternalLogin : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Map("/test/external", branch => branch.Run(async context =>
            {
                var parts = context.Request.Path.Value!.Trim('/').Split('/');
                context.User = (await context.AuthenticateAsync()).Principal ?? context.User;
                var accounts = context.RequestServices.GetRequiredService<AccountService>();
                var (result, error) = await accounts.CompleteExternalLogin(parts[0], parts[1], "Someone");
                context.Response.StatusCode = result == null ? StatusCodes.Status409Conflict : StatusCodes.Status200OK;
                await context.Response.WriteAsync(error ?? "");
            }));
            next(app);
        };
    }

    [Test]
    public async Task ExternalLogin_OfAnotherAccount_IsNotLinked()
    {
        await using var app = new TestApp(services: s => s.AddSingleton<IStartupFilter, FakeExternalLogin>());

        // Account A signs up with AniList.
        var a = Browser(app);
        await Assert.That((await a.GetAsync("/test/external/AniList/111")).StatusCode).IsEqualTo(HttpStatusCode.OK);
        var accountA = await a.GetFromJsonAsync<AccountDto>("/players/me/account", Json);

        // Account B, signed in with a passkey, tries to link the same AniList login.
        var b = Browser(app);
        var accountB = await Register(b, new FakeAuthenticator(), "Second");
        var refused = await b.GetAsync("/test/external/AniList/111");
        await Assert.That(refused.StatusCode).IsEqualTo(HttpStatusCode.Conflict);
        await Assert.That(await refused.Content.ReadAsStringAsync()).Contains("already linked to another account");

        // B stays B, and the login still belongs to A.
        var stillB = await b.GetFromJsonAsync<AccountDto>("/players/me/account", Json);
        await Assert.That(stillB!.DisplayName).IsEqualTo(accountB.DisplayName);
        await Assert.That(stillB.Logins.Length).IsEqualTo(0);

        // Linking a login nobody has works, and signing in with A's login on a fresh device still reaches A.
        await Assert.That((await b.GetAsync("/test/external/MyAnimeList/222")).StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That((await b.GetFromJsonAsync<AccountDto>("/players/me/account", Json))!.Logins.Length).IsEqualTo(1);
        var fresh = Browser(app);
        await Assert.That((await fresh.GetAsync("/test/external/AniList/111")).StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That((await fresh.GetFromJsonAsync<AccountDto>("/players/me/account", Json))!.DisplayName)
            .IsEqualTo(accountA!.DisplayName);
    }
}
