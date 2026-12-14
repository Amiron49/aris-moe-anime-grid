using System.Text.Json;
using Aris.Moe.Anime.Grid.Core.Daily;
using Aris.Moe.Anime.Grid.DataAccess;
using Aris.Moe.Anime.Grid.DataAccess.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.Discord;

public record AnnouncementPayload(DateOnly Date, ulong? RoleId, bool Labels);

public record ResultPayload(Guid PlayerId, ulong DiscordUserId, DateOnly Date);

public record VotePayload(Guid VoteId);

/// <summary>
/// Wakes the outbox sender when something was queued, so posts go out within seconds.
/// </summary>
public class DiscordOutboxSignal
{
    private readonly SemaphoreSlim _signal = new(0, 1);

    public void Notify()
    {
        if (_signal.CurrentCount == 0)
        {
            try { _signal.Release(); }
            catch (SemaphoreFullException) { }
        }
    }

    public Task<bool> Wait(TimeSpan timeout, CancellationToken ct) => _signal.WaitAsync(timeout, ct);
}

public enum QueueOutcome
{
    Queued,
    AlreadyQueued
}

/// <summary>
/// Writes posts to the outbox. Each post has a key, so the same announcement or result is never queued twice.
/// </summary>
public class DiscordOutboxQueue(
    GridDbContext db,
    DiscordOutboxSignal signal,
    TimeProvider timeProvider,
    IOptionsMonitor<DiscordOptions> options)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static string AnnouncementKey(DateOnly date, ulong guildId) => $"announce:{date:yyyy-MM-dd}:{guildId}";

    public static string ResultKey(DateOnly date, Guid playerId, ulong guildId) => $"result:{date:yyyy-MM-dd}:{playerId:N}:{guildId}";

    /// <summary>
    /// Queues the announcement of <paramref name="date"/> for every server that wants it. Returns how many were queued.
    /// </summary>
    public async Task<int> QueueAnnouncements(DateOnly date, CancellationToken ct = default)
    {
        if (!options.CurrentValue.Enabled)
            return 0;

        var guilds = await db.DiscordGuilds.AsNoTracking()
            .Where(g => g.AnnounceEnabled && g.ChannelId != null)
            .ToListAsync(ct);

        var queued = 0;
        foreach (var guild in guilds)
        {
            var payload = new AnnouncementPayload(date, guild.AnnounceRoleId, guild.AnnounceLabels);
            if (await Add(DiscordPostKind.Announcement, guild.GuildId, guild.ChannelId!.Value, AnnouncementKey(date, guild.GuildId), payload, ct) == QueueOutcome.Queued)
                queued++;
        }

        return queued;
    }

    public static string VoteKey(Guid voteId, bool closed, ulong guildId) =>
        $"vote:{voteId:N}:{(closed ? "closed" : "opened")}:{guildId}";

    /// <summary>
    /// Queues a nerf vote's opening or result for every server that opted in to vote announcements. Returns how many
    /// were queued.
    /// </summary>
    public async Task<int> QueueVote(Guid voteId, bool closed, CancellationToken ct = default)
    {
        if (!options.CurrentValue.Enabled)
            return 0;

        var guilds = await db.DiscordGuilds.AsNoTracking()
            .Where(g => g.AnnounceVotes && g.ChannelId != null)
            .ToListAsync(ct);

        var queued = 0;
        foreach (var guild in guilds)
        {
            var kind = closed ? DiscordPostKind.VoteClosed : DiscordPostKind.VoteOpened;
            if (await Add(kind, guild.GuildId, guild.ChannelId!.Value, VoteKey(voteId, closed, guild.GuildId),
                    new VotePayload(voteId), ct) == QueueOutcome.Queued)
                queued++;
        }

        return queued;
    }

    /// <summary>
    /// Queues the open votes (those meant to be announced) for one server, for when it opts in or picks a channel after
    /// they opened. Votes already posted there aren't posted again. Returns how many were queued.
    /// </summary>
    public async Task<int> QueueOpenVotes(DbDiscordGuild guild, CancellationToken ct = default)
    {
        if (!options.CurrentValue.Enabled || !guild.AnnounceVotes || guild.ChannelId is not { } channelId)
            return 0;

        var open = await db.NerfVotes.AsNoTracking()
            .Where(v => v.ClosedAt == null && v.Announce)
            .OrderBy(v => v.CreatedAt)
            .Select(v => v.Id)
            .ToListAsync(ct);

        var queued = 0;
        foreach (var voteId in open)
            if (await Add(DiscordPostKind.VoteOpened, guild.GuildId, channelId, VoteKey(voteId, false, guild.GuildId),
                    new VotePayload(voteId), ct) == QueueOutcome.Queued)
                queued++;

        return queued;
    }

    /// <summary>
    /// Queues a player's result for every server where they turned autopost on. Only today's puzzle is posted
    /// automatically.
    /// </summary>
    public async Task<int> QueueAutoposts(Guid playerId, DateOnly date, CancellationToken ct = default)
    {
        if (!options.CurrentValue.Enabled)
            return 0;

        var link = await db.DiscordLinks.AsNoTracking().FirstOrDefaultAsync(l => l.PlayerId == playerId, ct);
        if (link == null)
            return 0;

        var guilds = await (
                from autopost in db.DiscordAutoposts.AsNoTracking()
                where autopost.PlayerId == playerId
                join guild in db.DiscordGuilds on autopost.GuildId equals guild.GuildId
                where guild.ResultsEnabled && guild.ChannelId != null
                select guild)
            .ToListAsync(ct);

        var queued = 0;
        foreach (var guild in guilds)
            if (await QueueResult(guild, link.DiscordUserId, playerId, date, ct) == QueueOutcome.Queued)
                queued++;

        return queued;
    }

    public Task<QueueOutcome> QueueResult(DbDiscordGuild guild, ulong discordUserId, Guid playerId, DateOnly date,
        CancellationToken ct = default) =>
        Add(DiscordPostKind.Result, guild.GuildId, guild.ChannelId!.Value, ResultKey(date, playerId, guild.GuildId),
            new ResultPayload(playerId, discordUserId, date), ct);

    private async Task<QueueOutcome> Add<T>(DiscordPostKind kind, ulong guildId, ulong channelId, string key, T payload,
        CancellationToken ct)
    {
        if (await db.DiscordOutbox.AnyAsync(o => o.DedupKey == key, ct))
            return QueueOutcome.AlreadyQueued;

        var now = timeProvider.GetUtcNow();
        db.DiscordOutbox.Add(new DbDiscordOutbox
        {
            Id = Guid.NewGuid(),
            Kind = kind,
            GuildId = guildId,
            ChannelId = channelId,
            DedupKey = key,
            PayloadJson = JsonSerializer.Serialize(payload, Json),
            CreatedAt = now,
            NextAttemptAt = now
        });

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Queued at the same moment by another request.
            db.ChangeTracker.Clear();
            return QueueOutcome.AlreadyQueued;
        }

        signal.Notify();
        return QueueOutcome.Queued;
    }
}

/// <summary>
/// Called when a player finishes a grid. Never throws: Discord must not break the game.
/// </summary>
public class GridFinishedNotifier(
    IServiceScopeFactory scopeFactory,
    IPuzzleClock clock,
    IOptionsMonitor<DiscordOptions> options,
    ILogger<GridFinishedNotifier> logger)
{
    public async Task Finished(Guid playerId, DateOnly date)
    {
        if (!options.CurrentValue.Enabled || date != clock.Today)
            return;

        try
        {
            // Own scope: the request's DbContext may hold tracked game entities.
            using var scope = scopeFactory.CreateScope();
            await scope.ServiceProvider.GetRequiredService<DiscordOutboxQueue>().QueueAutoposts(playerId, date);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not queue Discord results for player {PlayerId}", playerId);
        }
    }
}
