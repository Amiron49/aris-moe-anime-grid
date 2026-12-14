using Aris.Moe.Anime.Grid.DataAccess;
using Aris.Moe.Anime.Grid.DataAccess.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.Discord;

/// <summary>
/// A Discord server that set up the bot, for admins.
/// </summary>
/// <param name="Name">The server's name from Discord; null when Discord won't say (for example the bot was removed).</param>
/// <param name="ChannelName">The posting channel's name from Discord, if known.</param>
/// <param name="AutopostPlayers">Players who have their results posted there.</param>
/// <param name="Sent">Posts sent there in total.</param>
/// <param name="Pending">Posts waiting to be sent.</param>
/// <param name="Failed">Posts given up on.</param>
public record AdminDiscordServerDto(
    string GuildId,
    string? Name,
    string? ChannelId,
    string? ChannelName,
    bool AnnounceEnabled,
    bool AnnounceLabels,
    string? AnnounceRoleId,
    bool ResultsEnabled,
    bool AnnounceVotes,
    int AutopostPlayers,
    int Sent,
    int Pending,
    int Failed,
    DateTimeOffset UpdatedAt);

/// <summary>
/// A queued, sent or failed post.
/// </summary>
/// <param name="Kind">Announcement, Result, VoteOpened or VoteClosed.</param>
/// <param name="Error">Why it was given up on.</param>
public record AdminDiscordPostDto(
    Guid Id,
    string Kind,
    string GuildId,
    string? GuildName,
    string ChannelId,
    DateTimeOffset CreatedAt,
    DateTimeOffset? SentAt,
    int Attempts,
    DateTimeOffset NextAttemptAt,
    string? Error);

/// <param name="Enabled">Whether the bot is on.</param>
/// <param name="LinkedUsers">Discord users linked to a player.</param>
/// <param name="Posts">The most recent posts, newest first.</param>
public record AdminDiscordDto(bool Enabled, AdminDiscordServerDto[] Servers, int LinkedUsers, AdminDiscordPostDto[] Posts);

/// <summary>
/// What admins see of the Discord bot: the servers that set it up and its recent posts.
/// </summary>
public class AdminDiscordService(
    GridDbContext db,
    IDiscordRestClient discord,
    IMemoryCache cache,
    IOptionsMonitor<DiscordOptions> options,
    TimeProvider timeProvider)
{
    public const int MaxPosts = 200;

    private static readonly TimeSpan NameLifetime = TimeSpan.FromHours(6);

    /// <param name="query">Part of a server or channel name, or an ID. Filters servers and posts.</param>
    /// <param name="failedOnly">Only posts given up on.</param>
    public async Task<AdminDiscordDto> Overview(string? query, bool failedOnly, int maxPosts, CancellationToken ct)
    {
        var guilds = await db.DiscordGuilds.AsNoTracking().ToListAsync(ct);
        var autoposts = await db.DiscordAutoposts.AsNoTracking()
            .GroupBy(a => a.GuildId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Count, ct);
        var outbox = await db.DiscordOutbox.AsNoTracking()
            .GroupBy(o => o.GuildId)
            .Select(g => new
            {
                g.Key,
                Sent = g.Count(o => o.SentAt != null),
                Pending = g.Count(o => o.SentAt == null && o.Error == null),
                Failed = g.Count(o => o.SentAt == null && o.Error != null)
            })
            .ToDictionaryAsync(g => g.Key, ct);

        var names = new Dictionary<ulong, string?>();
        var channelNames = new Dictionary<ulong, string?>();
        foreach (var guild in guilds)
        {
            names[guild.GuildId] = await NameOf(DiscordNameKind.Guild, guild.GuildId, ct);
            if (guild.ChannelId is { } channel)
                channelNames[channel] = await NameOf(DiscordNameKind.Channel, channel, ct);
        }

        var q = query?.Trim() ?? "";
        bool Matches(DbDiscordGuild g) =>
            q.Length == 0 ||
            g.GuildId.ToString().Contains(q) ||
            (g.ChannelId?.ToString().Contains(q) ?? false) ||
            (names.GetValueOrDefault(g.GuildId)?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false) ||
            (g.ChannelId is { } c && (channelNames.GetValueOrDefault(c)?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false));

        var shown = guilds.Where(Matches).ToList();
        var servers = shown
            .OrderBy(g => names.GetValueOrDefault(g.GuildId) ?? "￿", StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                var counts = outbox.GetValueOrDefault(g.GuildId);
                return new AdminDiscordServerDto(
                    g.GuildId.ToString(),
                    names.GetValueOrDefault(g.GuildId),
                    g.ChannelId?.ToString(),
                    g.ChannelId is { } c ? channelNames.GetValueOrDefault(c) : null,
                    g.AnnounceEnabled,
                    g.AnnounceLabels,
                    g.AnnounceRoleId?.ToString(),
                    g.ResultsEnabled,
                    g.AnnounceVotes,
                    autoposts.GetValueOrDefault(g.GuildId),
                    counts?.Sent ?? 0,
                    counts?.Pending ?? 0,
                    counts?.Failed ?? 0,
                    g.UpdatedAt);
            })
            .ToArray();

        // Posts of servers that match; with no query, every post (also of servers that are gone).
        var guildIds = shown.Select(g => g.GuildId).ToList();
        var posts = db.DiscordOutbox.AsNoTracking();
        if (q.Length > 0)
            posts = posts.Where(o => guildIds.Contains(o.GuildId));
        if (failedOnly)
            posts = posts.Where(o => o.SentAt == null && o.Error != null);
        // SQLite can't sort by DateTimeOffset, so the newest are picked here.
        var recent = (await posts.ToListAsync(ct))
            .OrderByDescending(o => o.CreatedAt)
            .Take(Math.Clamp(maxPosts, 1, MaxPosts))
            .Select(o => new AdminDiscordPostDto(o.Id, o.Kind.ToString(), o.GuildId.ToString(), names.GetValueOrDefault(o.GuildId),
                o.ChannelId.ToString(), o.CreatedAt, o.SentAt, o.Attempts, o.NextAttemptAt, o.Error))
            .ToArray();

        var linked = await db.DiscordLinks.CountAsync(ct);
        return new AdminDiscordDto(options.CurrentValue.Enabled, servers, linked, recent);
    }

    /// <summary>
    /// Sends a failed post again, to the server's current channel. False if the post is unknown, already sent or the
    /// server has no channel.
    /// </summary>
    public async Task<bool> Retry(Guid id, DiscordOutboxSignal signal, CancellationToken ct)
    {
        var row = await db.DiscordOutbox.FirstOrDefaultAsync(o => o.Id == id, ct);
        if (row == null || row.SentAt != null)
            return false;

        var guild = await db.DiscordGuilds.AsNoTracking().FirstOrDefaultAsync(g => g.GuildId == row.GuildId, ct);
        if (guild?.ChannelId is not { } channel)
            return false;

        row.ChannelId = channel;
        row.Error = null;
        row.NextAttemptAt = timeProvider.GetUtcNow();
        await db.SaveChangesAsync(ct);
        signal.Notify();
        return true;
    }

    private async Task<string?> NameOf(DiscordNameKind kind, ulong id, CancellationToken ct)
    {
        if (!options.CurrentValue.Enabled || string.IsNullOrEmpty(options.CurrentValue.BotToken))
            return null;

        var key = $"discord-name:{kind}:{id}";
        if (cache.TryGetValue(key, out string? name))
            return name;

        name = await discord.Name(kind, id, ct);
        cache.Set(key, name, new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = NameLifetime, Size = 1 });
        return name;
    }
}
