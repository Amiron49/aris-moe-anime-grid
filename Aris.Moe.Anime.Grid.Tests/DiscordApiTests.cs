using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Aris.Moe.Anime.Grid.Core.Daily;
using Aris.Moe.Anime.Grid.Core.Players;
using Aris.Moe.Anime.Grid.DataAccess;
using Aris.Moe.Anime.Grid.Discord;
using Aris.Moe.Anime.Grid.Dtos;
using Aris.Moe.Anime.Grid.Rendering;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;
using Org.BouncyCastle.Security;

namespace Aris.Moe.Anime.Grid.Tests;

/// <summary>
/// Records what the bot would have posted, and can answer with an error.
/// </summary>
public class FakeDiscord : IDiscordRestClient
{
    public List<(ulong Channel, DiscordMessage Message)> Sent { get; } = [];
    public Queue<DiscordSendResult> Answers { get; } = new();
    public JsonArray? Commands { get; private set; }

    public Task<DiscordSendResult> CreateMessage(ulong channelId, DiscordMessage message, CancellationToken ct)
    {
        var answer = Answers.Count > 0 ? Answers.Dequeue() : new DiscordSendResult(HttpStatusCode.OK);
        if (answer.Success)
            Sent.Add((channelId, message));
        return Task.FromResult(answer);
    }

    public Task<DiscordSendResult> OverwriteCommands(JsonArray commands, CancellationToken ct)
    {
        Commands = commands;
        return Task.FromResult(new DiscordSendResult(HttpStatusCode.OK));
    }

    public Dictionary<ulong, string> Names { get; } = new();

    public Task<string?> Name(DiscordNameKind kind, ulong id, CancellationToken ct) =>
        Task.FromResult(Names.TryGetValue(id, out var name) ? name : null);
}

public class NoCovers : ICoverSource
{
    public Task<byte[]?> Get(string url, CancellationToken ct) => Task.FromResult<byte[]?>(null);
}

public class DiscordApiTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private const ulong Guild = 1000;
    private const ulong Channel = 2000;
    private const ulong User = 3000;

    private sealed class Bot : IAsyncDisposable
    {
        private readonly Ed25519PrivateKeyParameters _key = new(new SecureRandom());
        public FakeDiscord Discord { get; } = new();
        public TestApp App { get; }

        public Bot(Dictionary<string, string>? settings = null)
        {
            var all = new Dictionary<string, string>
            {
                ["Discord:Enabled"] = "true",
                ["Discord:PublicKey"] = Convert.ToHexString(_key.GeneratePublicKey().GetEncoded()),
                ["Discord:ApplicationId"] = "42",
                ["Discord:BotToken"] = "token",
                ["Discord:BackgroundSending"] = "false",
                ["Discord:SiteUrl"] = "https://grid.example"
            };
            foreach (var (k, v) in settings ?? []) all[k] = v;

            App = new TestApp(settings: all, services: s =>
            {
                s.RemoveAll<IDiscordRestClient>();
                s.AddSingleton<IDiscordRestClient>(Discord);
                s.RemoveAll<ICoverSource>();
                s.AddSingleton<ICoverSource, NoCovers>();
            });
        }

        public async Task<HttpResponseMessage> Post(string path, JsonNode payload, bool sign = true)
        {
            var body = payload.ToJsonString();
            var timestamp = "1765180800";
            var request = new HttpRequestMessage(HttpMethod.Post, path)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            };

            var message = Encoding.UTF8.GetBytes(timestamp + body);
            var signer = new Ed25519Signer();
            signer.Init(true, _key);
            signer.BlockUpdate(message, 0, message.Length);
            var signature = signer.GenerateSignature();
            if (!sign)
                signature[0] ^= 0xFF;

            request.Headers.Add(DiscordSignature.SignatureHeader, Convert.ToHexString(signature));
            request.Headers.Add(DiscordSignature.TimestampHeader, timestamp);
            return await App.CreateClient().SendAsync(request);
        }

        /// <summary>
        /// Runs <c>/animegrid sub</c> and returns the reply text (and the whole reply).
        /// </summary>
        public async Task<(string Text, JsonNode Reply)> Command(string sub, Dictionary<string, string>? options = null,
            ulong user = User, bool manager = false, bool inGuild = true)
        {
            var subcommand = new JsonObject
            {
                ["type"] = 1,
                ["name"] = sub,
                ["options"] = new JsonArray((options ?? []).Select(o => (JsonNode)new JsonObject { ["name"] = o.Key, ["value"] = o.Value }).ToArray())
            };
            var userJson = new JsonObject { ["id"] = user.ToString(), ["username"] = $"user{user}", ["global_name"] = "Mir" };
            // autopost is its own command, /animegrid-autopost, with the options at the top.
            var data = sub == "autopost"
                ? new JsonObject { ["name"] = DiscordInteractions.AutopostCommandName, ["options"] = subcommand["options"]!.DeepClone() }
                : new JsonObject { ["name"] = "animegrid", ["options"] = new JsonArray(subcommand) };
            var interaction = new JsonObject { ["type"] = 2, ["data"] = data };
            if (inGuild)
            {
                interaction["guild_id"] = Guild.ToString();
                interaction["member"] = new JsonObject { ["user"] = userJson, ["permissions"] = manager ? "32" : "0" };
            }
            else
            {
                interaction["user"] = userJson;
            }

            var response = await Post("/discord/interactions", interaction);
            var reply = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
            return (reply["data"]!["content"]!.GetValue<string>(), reply);
        }

        /// <summary>
        /// Links Discord user <see cref="User"/> to the player of <paramref name="browser"/>.
        /// </summary>
        public async Task Link(HttpClient browser, ulong user = User)
        {
            var (_, reply) = await Command("link", user: user);
            var url = reply["data"]!["components"]![0]!["components"]![0]!["url"]!.GetValue<string>();
            var token = Uri.UnescapeDataString(url[(url.IndexOf("token=", StringComparison.Ordinal) + 6)..]);
            var response = await browser.PostAsJsonAsync("/discord/link", new DiscordLinkRequest(token), Json);
            await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        }

        public async Task<int> Send()
        {
            return await App.Services.GetRequiredService<DiscordOutboxSender>().SendDue(CancellationToken.None);
        }

        public T Scoped<T>(Func<IServiceProvider, T> use)
        {
            using var scope = App.Services.CreateScope();
            return use(scope.ServiceProvider);
        }

        public async Task SetUpServer()
        {
            await Command("channel", new() { ["channel"] = Channel.ToString() }, manager: true);
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();
    }

    private static async Task GiveUp(HttpClient client)
    {
        await client.GetAsync("/DailyAnimeGrid");
        await client.PostAsJsonAsync("/DailyAnimeGrid/GiveUp", new GiveUpRequest(null), Json);
    }

    [Test]
    public async Task Disabled_EverythingIs404()
    {
        await using var app = new TestApp();
        var client = app.CreateClient();
        await Assert.That((await client.PostAsync("/discord/interactions", new StringContent("{}"))).StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        await Assert.That((await client.GetAsync("/discord/link?token=x")).StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        var status = await client.GetFromJsonAsync<DiscordStatusDto>("/discord/me", Json);
        await Assert.That(status!.Enabled).IsFalse();
    }

    [Test]
    public async Task Interactions_CheckTheSignature_AndAnswerPings()
    {
        await using var bot = new Bot();
        var bad = await bot.Post("/discord/interactions", new JsonObject { ["type"] = 1 }, sign: false);
        await Assert.That(bad.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);

        var ping = await bot.Post("/discord/interactions", new JsonObject { ["type"] = 1 });
        await Assert.That(ping.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(JsonNode.Parse(await ping.Content.ReadAsStringAsync())!["type"]!.GetValue<int>()).IsEqualTo(1);
    }

    [Test]
    public async Task Commands_AreRegisteredOnStartup()
    {
        await using var bot = new Bot();
        bot.App.CreateClient(); // starts the app and its background services
        for (var i = 0; i < 100 && bot.Discord.Commands == null; i++)
            await Task.Delay(20);

        var options = bot.Discord.Commands!.Single(c => c!["name"]!.GetValue<string>() == "animegrid")!["options"]!.AsArray().Select(o => o!["name"]!.GetValue<string>()).ToList();
        await Assert.That(options).Contains("link");
        await Assert.That(options).Contains("announce-role");
        await Assert.That(options).DoesNotContain("autopost");

        // Its own command, so a server can limit who uses it without limiting /animegrid.
        var autopost = bot.Discord.Commands!.Single(c => c!["name"]!.GetValue<string>() == "animegrid-autopost")!;
        await Assert.That(autopost["options"]![0]!["name"]!.GetValue<string>()).IsEqualTo("state");
        await Assert.That(autopost["default_member_permissions"]).IsNull();
    }

    [Test]
    public async Task Link_TiesTheDiscordUserToThisBrowsersPlayer()
    {
        await using var bot = new Bot();
        var browser = bot.App.CreateClient();
        var (text, reply) = await bot.Command("link", inGuild: false);

        await Assert.That(text).Contains("10 minutes");
        await Assert.That(reply["data"]!["flags"]!.GetValue<int>()).IsEqualTo(64);
        var url = reply["data"]!["components"]![0]!["components"]![0]!["url"]!.GetValue<string>();
        await Assert.That(url).StartsWith("https://grid.example/link/discord?token=");
        var token = Uri.UnescapeDataString(url[(url.IndexOf("token=", StringComparison.Ordinal) + 6)..]);

        var preview = await browser.GetFromJsonAsync<DiscordLinkPreviewDto>($"/discord/link?token={Uri.EscapeDataString(token)}", Json);
        await Assert.That(preview!.Username).IsEqualTo("Mir");
        await Assert.That(preview.AlreadyLinked).IsFalse();

        var tampered = await browser.PostAsJsonAsync("/discord/link", new DiscordLinkRequest(token[..^3] + "abc"), Json);
        await Assert.That(tampered.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);

        var linked = await (await browser.PostAsJsonAsync("/discord/link", new DiscordLinkRequest(token), Json))
            .Content.ReadFromJsonAsync<DiscordStatusDto>(Json);
        await Assert.That(linked!.Username).IsEqualTo("Mir");
        var status = await browser.GetFromJsonAsync<DiscordStatusDto>("/discord/me", Json);
        await Assert.That(status!.Username).IsEqualTo("Mir");
        // View Channel, Send Messages, Embed Links, Attach Files.
        await Assert.That(status.InviteUrl).IsEqualTo(
            "https://discord.com/oauth2/authorize?client_id=42&scope=bot+applications.commands&permissions=52224");
    }

    [Test]
    public async Task Link_ExpiredTokenIsRefused()
    {
        await using var bot = new Bot(new() { ["Discord:LinkTokenLifetime"] = "00:00:01" });
        var (_, reply) = await bot.Command("link");
        var url = reply["data"]!["components"]![0]!["components"]![0]!["url"]!.GetValue<string>();
        await Task.Delay(1500);
        var response = await bot.App.CreateClient().GetAsync("/discord/link?" + url[(url.IndexOf('?') + 1)..]);
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
    }

    [Test]
    public async Task Relinking_MovesTheLinkAndAutopost()
    {
        await using var bot = new Bot();
        await bot.SetUpServer();
        var phone = bot.App.CreateClient();
        await bot.Link(phone);
        await bot.Command("autopost", new() { ["state"] = "on" });

        var laptop = bot.App.CreateClient();
        await bot.Link(laptop);

        await Assert.That((await phone.GetFromJsonAsync<DiscordStatusDto>("/discord/me", Json))!.Username).IsNull();
        var moved = await laptop.GetFromJsonAsync<DiscordStatusDto>("/discord/me", Json);
        await Assert.That(moved!.Username).IsEqualTo("Mir");
        await Assert.That(moved.AutopostServers).IsEqualTo(1);
    }

    [Test]
    public async Task ServerSettings_NeedManageServer()
    {
        await using var bot = new Bot();
        var (refused, _) = await bot.Command("channel", new() { ["channel"] = Channel.ToString() });
        await Assert.That(refused).Contains("Manage Server");

        var (ok, _) = await bot.Command("channel", new() { ["channel"] = Channel.ToString() }, manager: true);
        await Assert.That(ok).Contains($"<#{Channel}>");
        await bot.Command("announce-role", new() { ["role"] = "77" }, manager: true);
        await bot.Command("results", new() { ["state"] = "off" }, manager: true);

        var guild = bot.Scoped(sp => sp.GetRequiredService<GridDbContext>().DiscordGuilds.Single());
        await Assert.That(guild.ChannelId).IsEqualTo(Channel);
        await Assert.That(guild.AnnounceRoleId).IsEqualTo(77UL);
        await Assert.That(guild.ResultsEnabled).IsFalse();

        var (dm, _) = await bot.Command("announce", new() { ["state"] = "off" }, manager: true, inGuild: false);
        await Assert.That(dm).Contains("only works in a server");
    }

    [Test]
    public async Task Autopost_PostsTheResultWithASpoilerImage_WithoutPinging()
    {
        await using var bot = new Bot();
        await bot.SetUpServer();
        var browser = bot.App.CreateClient();

        var (notLinked, _) = await bot.Command("autopost", new() { ["state"] = "on" });
        await Assert.That(notLinked).Contains("/animegrid link");

        await bot.Link(browser);
        await bot.Command("autopost", new() { ["state"] = "on" });
        await GiveUp(browser);

        await Assert.That(await bot.Send()).IsEqualTo(1);
        var (channel, message) = bot.Discord.Sent.Single();
        await Assert.That(channel).IsEqualTo(Channel);
        await Assert.That(message.Content).StartsWith($"<@{User}> finished Anime Grid ");
        await Assert.That(message.Content).Contains("Score 0 · 0 mistakes · 0 guesses (gave up)");
        await Assert.That(message.Content).Contains("⬜⬜⬜");
        await Assert.That(message.AllowedMentions!["parse"]!.AsArray().Count).IsEqualTo(0);
        await Assert.That(message.File!.FileName).StartsWith("SPOILER_grid-");
        await Assert.That(message.File.Content.Take(4).ToArray()).IsEquivalentTo(new byte[] { 0x89, 0x50, 0x4E, 0x47 });

        // Nothing is sent twice.
        await Assert.That(await bot.Send()).IsEqualTo(0);
    }

    [Test]
    public async Task ResultCommand_PostsOnce_OnlyFinishedGrids()
    {
        await using var bot = new Bot();
        await bot.SetUpServer();
        var browser = bot.App.CreateClient();
        await bot.Link(browser);

        await browser.GetAsync("/DailyAnimeGrid");
        var (unfinished, _) = await bot.Command("result");
        await Assert.That(unfinished).Contains("haven't finished");

        await GiveUp(browser);
        var (posting, _) = await bot.Command("result");
        await Assert.That(posting).Contains("Posting");
        var (again, _) = await bot.Command("result");
        await Assert.That(again).Contains("already posted");

        var (future, _) = await bot.Command("result", new() { ["date"] = "2999-01-01" });
        await Assert.That(future).Contains("isn't out yet");
        await Assert.That(await bot.Send()).IsEqualTo(1);
    }

    [Test]
    public async Task Announcement_ListsLabels_AndPingsTheRole()
    {
        await using var bot = new Bot();
        await bot.SetUpServer();
        await bot.Command("announce-role", new() { ["role"] = "77" }, manager: true);
        var today = bot.Scoped(sp => sp.GetRequiredService<IPuzzleClock>().Today);

        await bot.Scoped(sp => sp.GetRequiredService<DiscordOutboxQueue>().QueueAnnouncements(today));
        await bot.Scoped(sp => sp.GetRequiredService<DiscordOutboxQueue>().QueueAnnouncements(today)); // no duplicate
        await Assert.That(await bot.Send()).IsEqualTo(1);

        var message = bot.Discord.Sent.Single().Message;
        await Assert.That(message.Content).StartsWith($"<@&77> Anime Grid {today:yyyy-MM-dd} is out!");
        await Assert.That(message.Content).Contains("Columns: ");
        await Assert.That(message.Content).EndsWith("https://grid.example");
        await Assert.That(message.AllowedMentions!["roles"]![0]!.GetValue<string>()).IsEqualTo("77");
    }

    [Test]
    public async Task Votes_AreOnlyAnnouncedInServersThatOptedIn()
    {
        await using var bot = new Bot();
        await bot.SetUpServer();
        var admin = bot.App.CreateClient();
        admin.DefaultRequestHeaders.Add("X-Admin-Key", TestApp.AdminKey);
        var clue = (await admin.GetFromJsonAsync<AdminNerfClueDto[]>("/admin/clue-nerfs/clues?q=tag", Json))![0];

        // Off by default.
        await admin.PostAsJsonAsync("/admin/clue-votes", new AdminCreateNerfVoteRequest(clue.Identity, null, true), Json);
        await Assert.That(await bot.Send()).IsEqualTo(0);
        var first = (await admin.GetFromJsonAsync<NerfVoteDto[]>("/admin/clue-votes", Json))!.Single();
        await admin.DeleteAsync($"/admin/clue-votes/{first.Id}");

        var (answer, _) = await bot.Command("announce-votes", new() { ["state"] = "on" }, manager: true);
        await Assert.That(answer).Contains("community votes");

        await admin.PostAsJsonAsync("/admin/clue-votes", new AdminCreateNerfVoteRequest(clue.Identity, null, true), Json);
        await Assert.That(await bot.Send()).IsEqualTo(1);
        var opened = bot.Discord.Sent.Last().Message.Content;
        await Assert.That(opened).Contains(clue.Label);
        await Assert.That(opened).Contains("in the top 100");
        await Assert.That(opened).Contains("https://grid.example/votes");

        var vote = (await admin.GetFromJsonAsync<NerfVoteDto[]>("/admin/clue-votes", Json))!.Single();
        await admin.PostAsync($"/admin/clue-votes/{vote.Id}/close", null);
        await Assert.That(await bot.Send()).IsEqualTo(1);
        await Assert.That(bot.Discord.Sent.Last().Message.Content).Contains("no change (0 votes)");

        // A vote the admin didn't want announced isn't.
        await admin.PostAsJsonAsync("/admin/clue-votes", new AdminCreateNerfVoteRequest(clue.Identity, null, false), Json);
        await Assert.That(await bot.Send()).IsEqualTo(0);
    }

    [Test]
    public async Task OptingInToVotes_PostsTheVotesAlreadyOpen()
    {
        await using var bot = new Bot();
        await bot.SetUpServer();
        var admin = bot.App.CreateClient();
        admin.DefaultRequestHeaders.Add("X-Admin-Key", TestApp.AdminKey);
        var clues = (await admin.GetFromJsonAsync<AdminNerfClueDto[]>("/admin/clue-nerfs/clues?q=tag", Json))!;
        await admin.PostAsJsonAsync("/admin/clue-votes", new AdminCreateNerfVoteRequest(clues[0].Identity, null, true), Json);
        await admin.PostAsJsonAsync("/admin/clue-votes", new AdminCreateNerfVoteRequest(clues[1].Identity, null, false), Json);
        await Assert.That(await bot.Send()).IsEqualTo(0);

        var (answer, _) = await bot.Command("announce-votes", new() { ["state"] = "on" }, manager: true);
        await Assert.That(answer).Contains("the vote that's open right now");
        await Assert.That(await bot.Send()).IsEqualTo(1);
        await Assert.That(bot.Discord.Sent.Last().Message.Content).Contains(clues[0].Label);

        // Turning it on again doesn't post the same vote twice.
        await bot.Command("announce-votes", new() { ["state"] = "on" }, manager: true);
        await Assert.That(await bot.Send()).IsEqualTo(0);
    }

    [Test]
    public async Task Admin_SeesServersWithNames_FiltersThem_AndRetriesFailedPosts()
    {
        await using var bot = new Bot();
        await bot.SetUpServer();
        await bot.Command("announce-votes", new() { ["state"] = "on" }, manager: true);
        bot.Discord.Names[Guild] = "Anime Club";
        bot.Discord.Names[Channel] = "grid-posts";
        var today = bot.Scoped(sp => sp.GetRequiredService<IPuzzleClock>().Today);
        await bot.Scoped(sp => sp.GetRequiredService<DiscordOutboxQueue>().QueueAnnouncements(today));
        bot.Discord.Answers.Enqueue(new DiscordSendResult(HttpStatusCode.Forbidden, null, "Missing Access"));
        await bot.Send();

        var admin = bot.App.CreateClient();
        admin.DefaultRequestHeaders.Add("X-Admin-Key", TestApp.AdminKey);
        var overview = (await admin.GetFromJsonAsync<AdminDiscordDto>("/admin/discord-servers", Json))!;
        var server = overview.Servers.Single();
        await Assert.That(server.Name).IsEqualTo("Anime Club");
        // A forbidden channel is dropped, so the server shows without one.
        await Assert.That(server.ChannelId).IsNull();
        await Assert.That(server.AnnounceVotes).IsTrue();
        await Assert.That(server.Failed).IsEqualTo(1);
        var failed = overview.Posts.Single();
        await Assert.That(failed.Error).Contains("403");

        await Assert.That((await admin.GetFromJsonAsync<AdminDiscordDto>("/admin/discord-servers?q=club", Json))!.Servers).HasCount(1);
        var none = (await admin.GetFromJsonAsync<AdminDiscordDto>("/admin/discord-servers?q=nothing", Json))!;
        await Assert.That(none.Servers).IsEmpty();
        await Assert.That(none.Posts).IsEmpty();

        // No channel: nowhere to retry to. Once the server picks one again, it works.
        await Assert.That((await admin.PostAsync($"/admin/discord-servers/posts/{failed.Id}/retry", null)).StatusCode)
            .IsEqualTo(HttpStatusCode.Conflict);
        await bot.SetUpServer();
        var again = (await admin.GetFromJsonAsync<AdminDiscordDto>("/admin/discord-servers", Json))!.Servers.Single();
        await Assert.That(again.ChannelName).IsEqualTo("grid-posts");
        await Assert.That((await admin.PostAsync($"/admin/discord-servers/posts/{failed.Id}/retry", null)).StatusCode)
            .IsEqualTo(HttpStatusCode.NoContent);
        await Assert.That(await bot.Send()).IsEqualTo(1);
        await Assert.That((await admin.PostAsync($"/admin/discord-servers/posts/{failed.Id}/retry", null)).StatusCode)
            .IsEqualTo(HttpStatusCode.Conflict);

        var player = bot.App.CreateClient();
        await Assert.That((await player.GetAsync("/admin/discord-servers")).StatusCode).IsNotEqualTo(HttpStatusCode.OK);
    }

    [Test]
    public async Task Sending_WaitsOnRateLimits_AndStopsForAForbiddenChannel()
    {
        await using var bot = new Bot();
        await bot.SetUpServer();
        var today = bot.Scoped(sp => sp.GetRequiredService<IPuzzleClock>().Today);
        await bot.Scoped(sp => sp.GetRequiredService<DiscordOutboxQueue>().QueueAnnouncements(today));

        bot.Discord.Answers.Enqueue(new DiscordSendResult(HttpStatusCode.TooManyRequests, TimeSpan.FromMinutes(1)));
        await Assert.That(await bot.Send()).IsEqualTo(0);
        await Assert.That(await bot.Send()).IsEqualTo(0); // still waiting

        // Make it due again, then the channel turns out to be forbidden.
        bot.Scoped(sp =>
        {
            var db = sp.GetRequiredService<GridDbContext>();
            foreach (var row in db.DiscordOutbox) row.NextAttemptAt = DateTimeOffset.UnixEpoch;
            return db.SaveChanges();
        });
        bot.Discord.Answers.Enqueue(new DiscordSendResult(HttpStatusCode.Forbidden));
        await bot.Send();

        var guild = bot.Scoped(sp => sp.GetRequiredService<GridDbContext>().DiscordGuilds.Single());
        await Assert.That(guild.ChannelId).IsNull();
        var row = bot.Scoped(sp => sp.GetRequiredService<GridDbContext>().DiscordOutbox.Single());
        await Assert.That(row.Error).IsNotNull();
    }

    [Test]
    public async Task Unlinking_DeletingAndDeauthorizing_StopPosts()
    {
        await using var bot = new Bot();
        var browser = bot.App.CreateClient();
        await bot.Link(browser);
        var (unlinked, _) = await bot.Command("unlink");
        await Assert.That(unlinked).StartsWith("Unlinked");

        await bot.Link(browser);
        var export = await browser.GetStringAsync("/players/me/export");
        await Assert.That(export).Contains($"\"userId\": \"{User}\"");
        await browser.DeleteAsync("/players/me");
        await Assert.That(bot.Scoped(sp => sp.GetRequiredService<GridDbContext>().DiscordLinks.Count())).IsEqualTo(0);

        var other = bot.App.CreateClient();
        await bot.Link(other, user: 4000);
        await bot.Post("/discord/events", new JsonObject
        {
            ["version"] = 1,
            ["type"] = 1,
            ["event"] = new JsonObject
            {
                ["type"] = "APPLICATION_DEAUTHORIZED",
                ["data"] = new JsonObject { ["user"] = new JsonObject { ["id"] = "4000" } }
            }
        });
        await Assert.That(bot.Scoped(sp => sp.GetRequiredService<GridDbContext>().DiscordLinks.Count())).IsEqualTo(0);
    }

    [Test]
    public async Task Link_HeldByAnotherAccount_IsRefused()
    {
        await using var bot = new Bot();
        var phone = bot.App.CreateClient();
        phone.DefaultRequestHeaders.Add("Origin", "http://localhost");
        var options = await phone.PostAsJsonAsync("/auth/passkey/creation-options", new PasskeyCreationRequest("Mir"), Json);
        await phone.PostAsJsonAsync("/auth/passkey/register",
            new PasskeyRegisterRequest(new FakeAuthenticator().Create(await options.Content.ReadAsStringAsync()), "Mir"), Json);
        await bot.Link(phone);

        // Another browser, anonymous or signed in elsewhere, can't take the link away from the account.
        var laptop = bot.App.CreateClient();
        var (_, reply) = await bot.Command("link");
        var url = reply["data"]!["components"]![0]!["components"]![0]!["url"]!.GetValue<string>();
        var token = Uri.UnescapeDataString(url[(url.IndexOf("token=", StringComparison.Ordinal) + 6)..]);
        var response = await laptop.PostAsJsonAsync("/discord/link", new DiscordLinkRequest(token), Json);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Conflict);
        await Assert.That(await response.Content.ReadAsStringAsync()).Contains("already linked to another account");
        await Assert.That((await phone.GetFromJsonAsync<DiscordStatusDto>("/discord/me", Json))!.Username).IsEqualTo("Mir");
        await Assert.That((await laptop.GetFromJsonAsync<DiscordStatusDto>("/discord/me", Json))!.Username).IsNull();
    }

    [Test]
    public async Task SigningInToAnAccount_KeepsTheDiscordLink()
    {
        await using var bot = new Bot();
        var authenticator = new FakeAuthenticator();
        var phone = bot.App.CreateClient();
        phone.DefaultRequestHeaders.Add("Origin", "http://localhost");
        var options = await phone.PostAsJsonAsync("/auth/passkey/creation-options", new PasskeyCreationRequest("Mir"), Json);
        await phone.PostAsJsonAsync("/auth/passkey/register",
            new PasskeyRegisterRequest(authenticator.Create(await options.Content.ReadAsStringAsync()), "Mir"), Json);

        var laptop = bot.App.CreateClient();
        laptop.DefaultRequestHeaders.Add("Origin", "http://localhost");
        await bot.Link(laptop);
        var request = await laptop.PostAsync("/auth/passkey/request-options", null);
        await laptop.PostAsJsonAsync("/auth/passkey/login",
            new PasskeyLoginRequest(authenticator.Get(await request.Content.ReadAsStringAsync())), Json);

        await Assert.That((await phone.GetFromJsonAsync<DiscordStatusDto>("/discord/me", Json))!.Username).IsEqualTo("Mir");
    }
}
