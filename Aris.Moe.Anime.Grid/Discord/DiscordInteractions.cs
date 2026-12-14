using System.Globalization;
using System.Text.Json.Nodes;
using Aris.Moe.Anime.Grid.Core.Daily;
using Aris.Moe.Anime.Grid.Core.Grid;
using Aris.Moe.Anime.Grid.DataAccess;
using Aris.Moe.Anime.Grid.DataAccess.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.Discord;

/// <summary>
/// The <c>/animegrid</c> slash command. Every answer is ephemeral (only the person who ran the command sees it); the
/// actual posts go through the outbox.
/// </summary>
public class DiscordInteractions(
    GridDbContext db,
    DiscordOutboxQueue queue,
    DiscordLinkTokens tokens,
    IPuzzleClock clock,
    IDailyPuzzleService dailyPuzzle,
    IAnimeGridRepository grids,
    ILaunchCutoff cutoff,
    IOptionsMonitor<DiscordOptions> options,
    TimeProvider timeProvider)
{
    public const string CommandName = "animegrid";

    /// <summary>
    /// Autopost is its own command, so server owners can limit who may use it (Server Settings, Integrations) without
    /// limiting the rest of /animegrid. Discord only lets them set permissions per command, not per subcommand.
    /// </summary>
    public const string AutopostCommandName = "animegrid-autopost";

    // Discord permission bits
    private const ulong Administrator = 1UL << 3;
    private const ulong ManageGuild = 1UL << 5;

    // Interaction and response types
    private const int Ping = 1;
    private const int ApplicationCommand = 2;
    private const int Pong = 1;
    private const int ChannelMessage = 4;
    private const int Ephemeral = 1 << 6;

    /// <summary>
    /// The command definitions registered with Discord.
    /// </summary>
    public static JsonArray Commands()
    {
        static JsonObject OnOff(string description) => new()
        {
            ["type"] = 3,
            ["name"] = "state",
            ["description"] = description,
            ["required"] = true,
            ["choices"] = new JsonArray(
                new JsonObject { ["name"] = "on", ["value"] = "on" },
                new JsonObject { ["name"] = "off", ["value"] = "off" })
        };

        static JsonObject Sub(string name, string description, params JsonObject[] parameters) => new()
        {
            ["type"] = 1,
            ["name"] = name,
            ["description"] = description,
            ["options"] = new JsonArray(parameters.Select(p => (JsonNode)p).ToArray())
        };

        return new JsonArray(new JsonObject
        {
            ["name"] = AutopostCommandName,
            ["description"] = "Post my results in this server when I finish today's grid",
            ["type"] = 1,
            ["integration_types"] = new JsonArray(0),
            // Servers only; open to everyone unless the server limits it.
            ["contexts"] = new JsonArray(0),
            ["options"] = new JsonArray(OnOff("Post automatically?"))
        }, new JsonObject
        {
            ["name"] = CommandName,
            ["description"] = "The daily anime puzzle",
            ["type"] = 1,
            ["integration_types"] = new JsonArray(0),
            ["contexts"] = new JsonArray(0, 1),
            ["options"] = new JsonArray(
                Sub("link", "Link your Discord account to the browser you play in"),
                Sub("unlink", "Remove the link between Discord and your Anime Grid player"),
                Sub("result", "Post my result in this server once", new JsonObject
                {
                    ["type"] = 3, ["name"] = "date", ["description"] = "Puzzle date as YYYY-MM-DD (default: today)",
                    ["required"] = false
                }),
                Sub("channel", "(Server managers) Where the bot posts", new JsonObject
                {
                    ["type"] = 7, ["name"] = "channel", ["description"] = "A text channel", ["required"] = true,
                    ["channel_types"] = new JsonArray(0, 5)
                }),
                Sub("announce", "(Server managers) Announce each new puzzle", OnOff("Announce?")),
                Sub("announce-role", "(Server managers) Ping a role with the announcement; leave empty for none",
                    new JsonObject
                    {
                        ["type"] = 8, ["name"] = "role", ["description"] = "Role to ping", ["required"] = false
                    }),
                Sub("announce-labels", "(Server managers) Show the puzzle's rows and columns in the announcement",
                    OnOff("Show labels?")),
                Sub("results", "(Server managers) Allow players' results in this server", OnOff("Allow results?")),
                Sub("announce-votes", "(Server managers) Post community votes on clues and their results",
                    OnOff("Post votes?")))
        });
    }

    public async Task<JsonObject> Handle(JsonNode interaction, CancellationToken ct)
    {
        var type = interaction["type"]?.GetValue<int>();
        if (type == Ping)
            return new JsonObject { ["type"] = Pong };
        var command = interaction["data"]?["name"]?.GetValue<string>();
        if (type != ApplicationCommand || (command != CommandName && command != AutopostCommandName))
            return Reply("I don't know that command.");

        // /animegrid-autopost takes its options directly; /animegrid has them inside a subcommand.
        var sub = command == AutopostCommandName ? interaction["data"] : interaction["data"]?["options"]?[0];
        var name = command == AutopostCommandName ? "autopost" : sub?["name"]?.GetValue<string>() ?? "";
        var args = (sub?["options"] as JsonArray ?? [])
            .Where(o => o?["name"] != null)
            .ToDictionary(o => o!["name"]!.GetValue<string>(), o => o!["value"]);

        var user = interaction["member"]?["user"] ?? interaction["user"];
        var userId = ulong.Parse(user?["id"]?.GetValue<string>() ?? "0", CultureInfo.InvariantCulture);
        var username = user?["global_name"]?.GetValue<string>() ?? user?["username"]?.GetValue<string>() ?? "Discord user";
        ulong? guildId = interaction["guild_id"]?.GetValue<string>() is { } g ? ulong.Parse(g, CultureInfo.InvariantCulture) : null;
        var permissions = ulong.TryParse(interaction["member"]?["permissions"]?.GetValue<string>(), out var p) ? p : 0;
        var canManage = (permissions & (ManageGuild | Administrator)) != 0;

        string? Text(string key) => args.TryGetValue(key, out var v) ? v?.ToString() : null;
        bool On() => Text("state") == "on";

        switch (name)
        {
            case "link":
                return Link(userId, username);
            case "unlink":
                return await Unlink(userId, ct);
            case "autopost":
                return guildId is { } a ? await Autopost(userId, a, On(), ct) : ServerOnly();
            case "result":
                return guildId is { } r ? await PostResult(userId, r, Text("date"), ct) : ServerOnly();
        }

        if (guildId is not { } guild)
            return ServerOnly();
        if (!canManage)
            return Reply("Only people with the Manage Server permission can change this.");

        var config = await GuildConfig(guild, ct);
        string answer;
        switch (name)
        {
            case "channel":
                config.ChannelId = ulong.Parse(Text("channel") ?? "0", CultureInfo.InvariantCulture);
                answer = $"I'll post in <#{config.ChannelId}>. Announcements are {State(config.AnnounceEnabled)}, players' results are {(config.ResultsEnabled ? "allowed" : "off")}. " +
                         "Make sure I can view the channel, send messages and attach files there.";
                break;
            case "announce":
                config.AnnounceEnabled = On();
                answer = $"Daily announcements are {State(config.AnnounceEnabled)}.";
                break;
            case "announce-role":
                config.AnnounceRoleId = Text("role") is { } role ? ulong.Parse(role, CultureInfo.InvariantCulture) : null;
                answer = config.AnnounceRoleId is { } r ? $"Announcements will ping <@&{r}>." : "Announcements won't ping anyone.";
                break;
            case "announce-labels":
                config.AnnounceLabels = On();
                answer = config.AnnounceLabels ? "Announcements show the rows and columns." : "Announcements only show the link.";
                break;
            case "results":
                config.ResultsEnabled = On();
                answer = config.ResultsEnabled ? "Players can post their results here." : "No results will be posted here.";
                break;
            case "announce-votes":
                config.AnnounceVotes = On();
                answer = config.AnnounceVotes
                    ? "I'll post community votes on clues here, and their results."
                    : "Community votes won't be posted here.";
                break;
            default:
                return Reply("I don't know that command.");
        }

        config.UpdatedAt = timeProvider.GetUtcNow();
        await db.SaveChangesAsync(ct);

        // Votes that opened before this server opted in (or had a channel) are posted now.
        if (name is "announce-votes" or "channel" && await queue.QueueOpenVotes(config, ct) is var posted and > 0)
            answer += posted == 1 ? " I'll post the vote that's open right now." : $" I'll post the {posted} votes that are open right now.";
        if (config.ChannelId == null)
            answer += " Pick a channel with `/animegrid channel` so I can post.";
        return Reply(answer);
    }

    private JsonObject Link(ulong userId, string username)
    {
        var url = $"{options.CurrentValue.SiteUrl.TrimEnd('/')}/link/discord?token={Uri.EscapeDataString(tokens.Create(userId, username))}";
        var minutes = (int)options.CurrentValue.LinkTokenLifetime.TotalMinutes;
        var reply = Reply($"Open this in the browser you play Anime Grid in to link it to your Discord account. " +
                          "On a phone, Discord may open it in its own browser, where you aren't signed in: sign in there " +
                          $"first, or use Discord's \"Open in browser\". The link works for {minutes} minutes.");
        reply["data"]!["components"] = new JsonArray(new JsonObject
        {
            ["type"] = 1,
            ["components"] = new JsonArray(new JsonObject { ["type"] = 2, ["style"] = 5, ["label"] = "Link Anime Grid", ["url"] = url })
        });
        return reply;
    }

    private async Task<JsonObject> Unlink(ulong userId, CancellationToken ct)
    {
        var link = await db.DiscordLinks.FirstOrDefaultAsync(l => l.DiscordUserId == userId, ct);
        if (link == null)
            return Reply("Your Discord account isn't linked.");

        await db.DiscordAutoposts.Where(a => a.PlayerId == link.PlayerId).ExecuteDeleteAsync(ct);
        db.DiscordLinks.Remove(link);
        await db.SaveChangesAsync(ct);
        return Reply("Unlinked. I won't post your results anywhere any more.");
    }

    private async Task<JsonObject> Autopost(ulong userId, ulong guildId, bool on, CancellationToken ct)
    {
        var link = await db.DiscordLinks.AsNoTracking().FirstOrDefaultAsync(l => l.DiscordUserId == userId, ct);
        if (link == null)
            return LinkFirst();

        var existing = await db.DiscordAutoposts.FindAsync([link.PlayerId, guildId], ct);
        if (on && existing == null)
            db.DiscordAutoposts.Add(new DbDiscordAutopost { PlayerId = link.PlayerId, GuildId = guildId });
        if (!on && existing != null)
            db.DiscordAutoposts.Remove(existing);
        await db.SaveChangesAsync(ct);

        if (!on)
            return Reply("I won't post your results in this server automatically.");

        var config = await db.DiscordGuilds.AsNoTracking().FirstOrDefaultAsync(g => g.GuildId == guildId, ct);
        var note = config?.ChannelId == null
            ? " This server hasn't picked a channel yet, so nothing is posted until a server manager runs `/animegrid channel`."
            : !config.ResultsEnabled ? " Results are turned off in this server right now." : "";
        return Reply("When you finish today's grid, I'll post your result here." + note);
    }

    private async Task<JsonObject> PostResult(ulong userId, ulong guildId, string? dateText, CancellationToken ct)
    {
        var link = await db.DiscordLinks.AsNoTracking().FirstOrDefaultAsync(l => l.DiscordUserId == userId, ct);
        if (link == null)
            return LinkFirst();

        var date = clock.Today;
        if (!string.IsNullOrWhiteSpace(dateText) &&
            !DateOnly.TryParseExact(dateText.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
            return Reply("Use a date like 2026-12-08.");
        if (date > clock.Today)
            return Reply("That puzzle isn't out yet.");
        if (await cutoff.IsHidden(date, ct))
            return Reply($"There is no puzzle for {date:yyyy-MM-dd}.");

        var config = await db.DiscordGuilds.AsNoTracking().FirstOrDefaultAsync(g => g.GuildId == guildId, ct);
        if (config?.ChannelId == null)
            return Reply("This server hasn't picked a channel yet. A server manager can run `/animegrid channel`.");
        if (!config.ResultsEnabled)
            return Reply("Results are turned off in this server.");

        var definition = await dailyPuzzle.GetForDate(date);
        var grid = definition == null ? null : (await grids.Get(link.PlayerId, definition.Id)).FirstOrDefault();
        if (grid == null || !grid.IsFinished)
            return Reply($"You haven't finished the {date:yyyy-MM-dd} puzzle yet.");

        var queued = await queue.QueueResult(config, link.DiscordUserId, link.PlayerId, date, ct);
        return Reply(queued == QueueOutcome.Queued
            ? $"Posting your {date:yyyy-MM-dd} result in <#{config.ChannelId}>."
            : $"Your {date:yyyy-MM-dd} result was already posted here.");
    }

    private async Task<DbDiscordGuild> GuildConfig(ulong guildId, CancellationToken ct)
    {
        var config = await db.DiscordGuilds.FirstOrDefaultAsync(g => g.GuildId == guildId, ct);
        if (config != null)
            return config;

        config = new DbDiscordGuild { GuildId = guildId, UpdatedAt = timeProvider.GetUtcNow() };
        db.DiscordGuilds.Add(config);
        return config;
    }

    private static string State(bool on) => on ? "on" : "off";

    private static JsonObject ServerOnly() => Reply("This only works in a server.");

    private static JsonObject LinkFirst() => Reply("Link your Discord account first with `/animegrid link`.");

    public static JsonObject Reply(string content) => new()
    {
        ["type"] = ChannelMessage,
        ["data"] = new JsonObject
        {
            ["content"] = content,
            ["flags"] = Ephemeral,
            ["allowed_mentions"] = new JsonObject { ["parse"] = new JsonArray() }
        }
    };
}
