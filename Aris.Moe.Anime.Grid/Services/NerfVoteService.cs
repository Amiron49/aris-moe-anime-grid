using System.Text.Json.Nodes;
using Aris.Moe.Anime.Grid.Core.Grid;
using Aris.Moe.Anime.Grid.Core.Nerfs;
using Aris.Moe.Anime.Grid.DataAccess;
using Aris.Moe.Anime.Grid.DataAccess.Models;
using Aris.Moe.Anime.Grid.Discord;
using Aris.Moe.Anime.Grid.Dtos;
using Microsoft.EntityFrameworkCore;

namespace Aris.Moe.Anime.Grid.Services;

/// <summary>
/// Community votes on nerfing clues, and the active nerfs they (or admins) set. A nerf makes the grid generator leave
/// the clue out of a generation with a chance (see <see cref="GridGenerationOptions.Nerfs"/>).
/// </summary>
public class NerfVoteService(
    GridDbContext db,
    AdminAnimeService clues,
    AnimeRestrictionSerializer serializer,
    DiscordOutboxQueue discord,
    TimeProvider timeProvider,
    ILogger<NerfVoteService> logger)
{
    /// <summary>
    /// How many closed votes players see.
    /// </summary>
    public const int ClosedShown = 20;

    public enum Outcome
    {
        Done,
        NotFound,
        UnknownClue,
        AlreadyOpen,
        Closed,
        Invalid
    }

    private DateTime Now => timeProvider.GetUtcNow().UtcDateTime;

    /// <summary>
    /// Accounts seen within this long count for an admin's turnout.
    /// </summary>
    public static readonly TimeSpan ActiveWindow = TimeSpan.FromDays(7);

    /// <summary>
    /// Open votes and recently closed ones, as <paramref name="playerId"/> sees them. Counts per choice stay hidden until
    /// a vote closes.
    /// </summary>
    public async Task<NerfVotesDto> ForPlayer(Guid? playerId, bool canVote, CancellationToken ct)
    {
        await CloseExpired(ct);

        var open = await db.NerfVotes.AsNoTracking().Include(v => v.Ballots)
            .Where(v => v.ClosedAt == null)
            .OrderByDescending(v => v.CreatedAt)
            .ToListAsync(ct);
        var closed = await db.NerfVotes.AsNoTracking().Include(v => v.Ballots)
            .Where(v => v.ClosedAt != null)
            .OrderByDescending(v => v.ClosedAt)
            .Take(ClosedShown)
            .ToListAsync(ct);

        return new NerfVotesDto(
            await ToDtos(open, playerId, false, null),
            await ToDtos(closed, playerId, false, null),
            canVote);
    }

    /// <summary>
    /// Every vote, newest first, with the turnout among recently active accounts. Running tallies stay hidden from
    /// admins too, unless <paramref name="revealRunning"/>.
    /// </summary>
    public async Task<NerfVoteDto[]> All(bool revealRunning, CancellationToken ct)
    {
        await CloseExpired(ct);
        var votes = await db.NerfVotes.AsNoTracking().Include(v => v.Ballots)
            .OrderByDescending(v => v.CreatedAt)
            .ToListAsync(ct);
        return await ToDtos(votes, null, revealRunning, await ActiveAccounts(ct));
    }

    /// <summary>
    /// Accounts (not guests) seen within <see cref="ActiveWindow"/>.
    /// </summary>
    private async Task<HashSet<Guid>> ActiveAccounts(CancellationToken ct)
    {
        var cutoff = timeProvider.GetUtcNow() - ActiveWindow;
        // SQLite can't compare DateTimeOffset in queries, so the dates are compared here; there are few accounts.
        var accounts = await (
                from player in db.Players.AsNoTracking()
                join account in db.Users on player.Id equals account.Id
                select new { player.Id, player.LastSeenAt })
            .ToListAsync(ct);
        return accounts.Where(a => a.LastSeenAt >= cutoff).Select(a => a.Id).ToHashSet();
    }

    /// <summary>
    /// Casts or changes a player's vote.
    /// </summary>
    public async Task<Outcome> Cast(Guid voteId, Guid playerId, NerfLevel level, CancellationToken ct)
    {
        if (!Enum.IsDefined(level))
            return Outcome.Invalid;

        await CloseExpired(ct);
        var vote = await db.NerfVotes.FirstOrDefaultAsync(v => v.Id == voteId, ct);
        if (vote == null)
            return Outcome.NotFound;
        if (vote.ClosedAt != null)
            return Outcome.Closed;

        var ballot = await db.NerfBallots.FirstOrDefaultAsync(b => b.VoteId == voteId && b.PlayerId == playerId, ct);
        if (ballot == null)
            db.NerfBallots.Add(new DbNerfBallot { VoteId = voteId, PlayerId = playerId, Level = level, CastAt = Now });
        else
        {
            ballot.Level = level;
            ballot.CastAt = Now;
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Two requests of the same player at once: the other one counted.
            db.ChangeTracker.Clear();
        }

        return Outcome.Done;
    }

    /// <summary>
    /// Opens a vote on a clue the generator can pick. Only one vote per clue can be open at a time.
    /// </summary>
    public async Task<(Outcome Outcome, Guid? Id)> Create(AdminCreateNerfVoteRequest request, CancellationToken ct)
    {
        var clue = await clues.FindClue(request.Identity ?? "");
        if (clue == null)
            return (Outcome.UnknownClue, null);
        if (request.EndsAt is { } endsAt && endsAt <= timeProvider.GetUtcNow())
            return (Outcome.Invalid, null);

        await CloseExpired(ct);
        if (await db.NerfVotes.AnyAsync(v => v.Identity == clue.Identity && v.ClosedAt == null, ct))
            return (Outcome.AlreadyOpen, null);

        var vote = new DbNerfVote
        {
            Id = Guid.NewGuid(),
            Identity = clue.Identity,
            Label = clue.Explain(),
            Description = clue.Describe(),
            RestrictionJson = serializer.Serialize(clue).ToJsonString(),
            CreatedAt = Now,
            EndsAt = request.EndsAt?.UtcDateTime,
            Announce = request.Announce
        };
        db.NerfVotes.Add(vote);
        await db.SaveChangesAsync(ct);

        if (vote.Announce)
            await Announce(vote.Id, closed: false, ct);

        return (Outcome.Done, vote.Id);
    }

    /// <summary>
    /// Closes an open vote now and applies its result.
    /// </summary>
    public async Task<Outcome> Close(Guid voteId, CancellationToken ct)
    {
        var vote = await db.NerfVotes.Include(v => v.Ballots).FirstOrDefaultAsync(v => v.Id == voteId, ct);
        if (vote == null)
            return Outcome.NotFound;
        if (vote.ClosedAt != null)
            return Outcome.Closed;

        await CloseAndApply(vote, ct);
        return Outcome.Done;
    }

    /// <summary>
    /// Deletes a vote and its ballots. A nerf it already set stays.
    /// </summary>
    public async Task<Outcome> Delete(Guid voteId, CancellationToken ct)
    {
        var deleted = await db.NerfVotes.Where(v => v.Id == voteId).ExecuteDeleteAsync(ct);
        return deleted > 0 ? Outcome.Done : Outcome.NotFound;
    }

    /// <summary>
    /// Closes every open vote whose end has passed. Returns how many it closed.
    /// </summary>
    public async Task<int> CloseExpired(CancellationToken ct)
    {
        var now = Now;
        var expired = await db.NerfVotes.Include(v => v.Ballots)
            .Where(v => v.ClosedAt == null && v.EndsAt != null && v.EndsAt <= now)
            .ToListAsync(ct);

        foreach (var vote in expired)
            await CloseAndApply(vote, ct);

        return expired.Count;
    }

    /// <summary>
    /// Sets the vote's result to the median vote. Any result but "change nothing" replaces the clue's active nerf.
    /// </summary>
    private async Task CloseAndApply(DbNerfVote vote, CancellationToken ct)
    {
        var result = NerfLevels.Median(Counts(vote.Ballots));
        vote.ClosedAt = vote.EndsAt is { } endsAt && endsAt < Now ? endsAt : Now;
        vote.Result = result;

        if (result != NerfLevel.ChangeNothing)
            await Upsert(vote.Identity, vote.Label, result.DropChance(), vote.Id, ct);

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Nerf vote on {Clue} closed with {Result} from {Votes} votes.", vote.Identity, result,
            vote.Ballots.Count);

        if (vote.Announce)
            await Announce(vote.Id, closed: true, ct);
    }

    public async Task<AdminNerfDto[]> Nerfs(CancellationToken ct)
    {
        var nerfs = await db.RestrictionNerfs.AsNoTracking().OrderBy(n => n.Label).ToListAsync(ct);
        var result = new List<AdminNerfDto>(nerfs.Count);
        foreach (var n in nerfs)
            result.Add(new AdminNerfDto(n.Id, n.Identity, n.Label, ToPercent(n.DropChance), n.VoteId,
                new DateTimeOffset(DateTime.SpecifyKind(n.UpdatedAt, DateTimeKind.Utc)),
                await clues.FindClue(n.Identity) != null));
        return result.ToArray();
    }

    /// <summary>
    /// Sets a clue's nerf by hand. 0 removes it.
    /// </summary>
    public async Task<Outcome> SetNerf(AdminSetNerfRequest request, CancellationToken ct)
    {
        if (request.PercentLess is < 0 or > 100)
            return Outcome.Invalid;

        var identity = request.Identity ?? "";
        if (request.PercentLess == 0)
        {
            await db.RestrictionNerfs.Where(n => n.Identity == identity).ExecuteDeleteAsync(ct);
            return Outcome.Done;
        }

        var existing = await db.RestrictionNerfs.FirstOrDefaultAsync(n => n.Identity == identity, ct);
        if (existing != null)
        {
            existing.DropChance = request.PercentLess / 100.0;
            existing.UpdatedAt = Now;
            await db.SaveChangesAsync(ct);
            return Outcome.Done;
        }

        var clue = await clues.FindClue(identity);
        if (clue == null)
            return Outcome.UnknownClue;

        await Upsert(clue.Identity, clue.Explain(), request.PercentLess / 100.0, null, ct);
        await db.SaveChangesAsync(ct);
        return Outcome.Done;
    }

    public async Task<Outcome> DeleteNerf(Guid id, CancellationToken ct) =>
        await db.RestrictionNerfs.Where(n => n.Id == id).ExecuteDeleteAsync(ct) > 0 ? Outcome.Done : Outcome.NotFound;

    /// <summary>
    /// Candidate clues for an admin to pick, with their nerf and whether a vote on them is open.
    /// </summary>
    public async Task<AdminNerfClueDto[]> SearchClues(string? query, int max, CancellationToken ct)
    {
        var found = await clues.SearchClues(query, max);
        var identities = found.Select(c => c.Identity).ToList();
        var nerfs = await db.RestrictionNerfs.AsNoTracking()
            .Where(n => identities.Contains(n.Identity))
            .ToDictionaryAsync(n => n.Identity, n => n.DropChance, StringComparer.OrdinalIgnoreCase, ct);
        var open = (await db.NerfVotes.AsNoTracking()
                .Where(v => v.ClosedAt == null && identities.Contains(v.Identity))
                .Select(v => v.Identity)
                .ToListAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var result = new List<AdminNerfClueDto>(found.Length);
        foreach (var c in found)
            result.Add(new AdminNerfClueDto(c.Identity, c.Explain(), c.Describe(),
                nerfs.TryGetValue(c.Identity, out var chance) ? ToPercent(chance) : null,
                open.Contains(c.Identity), await clues.MatchCounts(c)));
        return result.ToArray();
    }

    /// <summary>
    /// A vote for the Discord announcement, or null if it was deleted.
    /// </summary>
    public async Task<NerfVoteDto?> Get(Guid voteId, CancellationToken ct)
    {
        var vote = await db.NerfVotes.AsNoTracking().Include(v => v.Ballots).FirstOrDefaultAsync(v => v.Id == voteId, ct);
        return vote == null ? null : (await ToDtos([vote], null, false, null))[0];
    }

    private async Task Announce(Guid voteId, bool closed, CancellationToken ct)
    {
        try
        {
            await discord.QueueVote(voteId, closed, ct);
        }
        catch (Exception ex)
        {
            // Discord is a side effect; the vote itself is saved.
            logger.LogWarning(ex, "Could not queue the Discord announcement of nerf vote {VoteId}.", voteId);
        }
    }

    private async Task Upsert(string identity, string label, double dropChance, Guid? voteId, CancellationToken ct)
    {
        var nerf = await db.RestrictionNerfs.FirstOrDefaultAsync(n => n.Identity == identity, ct);
        if (nerf == null)
        {
            nerf = new DbRestrictionNerf { Id = Guid.NewGuid(), Identity = identity };
            db.RestrictionNerfs.Add(nerf);
        }

        nerf.Label = label;
        nerf.DropChance = dropChance;
        nerf.VoteId = voteId;
        nerf.UpdatedAt = Now;
    }

    /// <param name="revealRunning">Show the counts of open votes too.</param>
    /// <param name="activeAccounts">For admins: the recently active accounts, for the turnout. Null leaves it out.</param>
    private async Task<NerfVoteDto[]> ToDtos(IEnumerable<DbNerfVote> votes, Guid? playerId, bool revealRunning,
        HashSet<Guid>? activeAccounts)
    {
        var result = new List<NerfVoteDto>();
        foreach (var v in votes)
        {
            var isOpen = v.ClosedAt == null;
            var counts = Counts(v.Ballots);
            result.Add(new NerfVoteDto(
                v.Id,
                v.Identity,
                v.Label,
                v.Description,
                Utc(v.CreatedAt),
                v.EndsAt is { } e ? Utc(e) : null,
                v.ClosedAt is { } c ? Utc(c) : null,
                isOpen,
                v.Ballots.Count,
                isOpen && !revealRunning
                    ? null
                    : Enum.GetValues<NerfLevel>()
                        .Select(l => new NerfVoteCountDto(l, ToPercent(l.DropChance()), counts.GetValueOrDefault(l)))
                        .ToArray(),
                v.Result,
                v.Result is { } r ? ToPercent(r.DropChance()) : null,
                playerId is { } p ? v.Ballots.FirstOrDefault(b => b.PlayerId == p)?.Level : null,
                v.Announce,
                await MatchCounts(v),
                activeAccounts == null ? null : Turnout(v, activeAccounts)));
        }

        return result.ToArray();
    }

    private async Task<ClueMatchCountsDto?> MatchCounts(DbNerfVote vote)
    {
        try
        {
            var restriction = serializer.Deserialize((JsonObject)JsonNode.Parse(vote.RestrictionJson)!);
            return await clues.MatchCounts(restriction);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not read the clue of nerf vote {VoteId}.", vote.Id);
            return null;
        }
    }

    private static NerfVoteTurnoutDto Turnout(DbNerfVote vote, HashSet<Guid> activeAccounts)
    {
        var voted = vote.Ballots.Count(b => activeAccounts.Contains(b.PlayerId));
        return new NerfVoteTurnoutDto(activeAccounts.Count, voted,
            activeAccounts.Count == 0 ? 0 : Math.Round(100.0 * voted / activeAccounts.Count, 1));
    }

    private static Dictionary<NerfLevel, int> Counts(IEnumerable<DbNerfBallot> ballots) =>
        ballots.GroupBy(b => b.Level).ToDictionary(g => g.Key, g => g.Count());

    private static int ToPercent(double chance) => (int)Math.Round(Math.Clamp(chance, 0, 1) * 100);

    private static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));
}
