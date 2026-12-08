using System.Linq.Expressions;
using Aris.Moe.Anime.Grid.Core;
using Aris.Moe.Anime.Grid.Core.Daily;
using Aris.Moe.Anime.Grid.Core.Players;
using Aris.Moe.Anime.Grid.DataAccess;
using Aris.Moe.Anime.Grid.Dtos;
using Microsoft.EntityFrameworkCore;

namespace Aris.Moe.Anime.Grid.Services;

/// <summary>
/// What the admin pages show and change: instance numbers, players, and how daily grids were played.
/// </summary>
public class AdminService(
    GridDbContext db,
    IPlayerRepository players,
    IAnimeRepository anime,
    IPuzzleClock clock,
    TimeProvider timeProvider,
    PlayerIdentity identity,
    AdminRoles roles)
{
    public const int DaysShown = 14;
    public const int MaxPageSize = 100;

    // SQLite (dev and tests) can't compare or sort DateTimeOffset in queries; those parts then run in memory.
    private bool IsSqlite => db.Database.ProviderName?.Contains("Sqlite", StringComparison.Ordinal) == true;

    public async Task<AdminStatsDto> Stats(CancellationToken ct)
    {
        var now = timeProvider.GetUtcNow();
        var today = clock.Today;
        var accountIds = db.Users.Select(u => u.Id);

        var days = await db.DailyChallenges.AsNoTracking()
            .Where(d => d.Date > today.AddDays(-DaysShown) && d.Date <= today)
            .OrderByDescending(d => d.Date)
            .Select(d => new { d.Date, d.GridDefinitionId })
            .ToListAsync(ct);
        var puzzleStats = await PuzzleStats(days.Select(d => d.GridDefinitionId).ToArray(), ct);
        var animeCount = anime.IsLoaded ? (await anime.GetAll()).Length : 0;

        return new AdminStatsDto(
            today,
            Players: await db.Players.CountAsync(ct),
            Accounts: await db.Users.CountAsync(ct),
            Guests: await db.Players.CountAsync(p => !accountIds.Contains(p.Id), ct),
            Admins: await db.Players.CountAsync(p => p.IsAdmin, ct),
            Active7Days: await CountSince(db.Players, p => p.LastSeenAt, now.AddDays(-7), ct),
            Active30Days: await CountSince(db.Players, p => p.LastSeenAt, now.AddDays(-30), ct),
            NewPlayers7Days: await CountSince(db.Players, p => p.CreatedAt, now.AddDays(-7), ct),
            NewAccounts7Days: await CountSince(db.Users, u => u.CreatedAt, now.AddDays(-7), ct),
            GridsPlayed: await db.AnimeGrids.CountAsync(ct),
            GridsFinished: await db.AnimeGrids.CountAsync(g => g.FinishedAt != null, ct),
            Guesses: await db.Guesses.CountAsync(ct),
            AnimeCount: animeCount,
            ScheduledUntil: await db.DailyChallenges.Where(d => d.Date >= today).MaxAsync(d => (DateOnly?)d.Date, ct),
            DiscordLinks: await db.DiscordLinks.CountAsync(ct),
            DiscordServers: await db.DiscordGuilds.CountAsync(g => g.ChannelId != null, ct),
            DiscordPending: await db.DiscordOutbox.CountAsync(o => o.SentAt == null && o.Error == null, ct),
            DiscordFailed: await CountSince(db.DiscordOutbox.Where(o => o.Error != null), o => o.CreatedAt, now.AddDays(-7), ct),
            days.Select(d => new AdminDayStatsDto(d.Date, puzzleStats[d.GridDefinitionId])).ToArray());
    }

    /// <summary>
    /// How each of the given grids has been played. Every ID is in the result, with zeros if nobody played it.
    /// </summary>
    public async Task<Dictionary<Guid, AdminPuzzleStatsDto>> PuzzleStats(IReadOnlyCollection<Guid> gridDefinitionIds,
        CancellationToken ct)
    {
        var grids = await db.AnimeGrids.AsNoTracking()
            .Where(g => gridDefinitionIds.Contains(g.GridDefinitionId))
            .Select(g => new
            {
                g.GridDefinitionId,
                Finished = g.FinishedAt != null,
                g.GaveUp,
                g.GuessCount,
                Score = g.Entries.Sum(e => e.CellScore)
            })
            .ToListAsync(ct);

        var byGrid = grids.ToLookup(g => g.GridDefinitionId);
        return gridDefinitionIds.Distinct().ToDictionary(id => id, id =>
        {
            var played = byGrid[id].ToList();
            var solved = played.Where(g => g.Finished && !g.GaveUp).ToList();
            return new AdminPuzzleStatsDto(
                played.Count,
                played.Count(g => g.Finished),
                played.Count(g => g.GaveUp),
                solved.Count > 0 ? Math.Round(solved.Average(g => g.Score), 1) : null,
                solved.Count > 0 ? Math.Round(solved.Average(g => g.GuessCount), 1) : null);
        });
    }

    /// <param name="query">Part of a display name, or a player ID.</param>
    /// <param name="page">From 1.</param>
    public async Task<AdminPlayerListDto> Players(string? query, AdminPlayerFilter filter, int page, int pageSize,
        CancellationToken ct)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);
        var accountIds = db.Users.Select(u => u.Id);

        var matches = db.Players.AsNoTracking();
        matches = filter switch
        {
            AdminPlayerFilter.Accounts => matches.Where(p => accountIds.Contains(p.Id)),
            AdminPlayerFilter.Guests => matches.Where(p => !accountIds.Contains(p.Id)),
            AdminPlayerFilter.Admins => matches.Where(p => p.IsAdmin),
            _ => matches
        };
        var text = query?.Trim();
        if (Guid.TryParse(text, out var id))
            matches = matches.Where(p => p.Id == id);
        else if (!string.IsNullOrEmpty(text))
        {
            var lower = text.ToLowerInvariant();
            matches = matches.Where(p => p.DisplayName != null && p.DisplayName.ToLower().Contains(lower));
        }

        var total = await matches.CountAsync(ct);
        List<Guid> ids;
        if (IsSqlite)
        {
            var all = await matches.Select(p => new { p.Id, p.LastSeenAt }).ToListAsync(ct);
            ids = all.OrderByDescending(p => p.LastSeenAt).ThenBy(p => p.Id)
                .Skip((page - 1) * pageSize).Take(pageSize).Select(p => p.Id).ToList();
        }
        else
        {
            ids = await matches.OrderByDescending(p => p.LastSeenAt).ThenBy(p => p.Id)
                .Skip((page - 1) * pageSize).Take(pageSize).Select(p => p.Id).ToListAsync(ct);
        }

        var dtos = await Describe(ids, ct);
        return new AdminPlayerListDto(total, page, pageSize, ids.Select(i => dtos[i]).ToArray());
    }

    public async Task<AdminPlayerDto?> Player(Guid id, CancellationToken ct)
    {
        var dtos = await Describe([id], ct);
        return dtos.GetValueOrDefault(id);
    }

    public enum Outcome
    {
        Done,
        NotFound,
        NeedsAccount,
        NotYourself
    }

    public async Task<Outcome> SetAdmin(Guid id, bool isAdmin, CancellationToken ct)
    {
        var player = await db.Players.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (player == null)
            return Outcome.NotFound;
        if (!isAdmin && id == identity.CurrentPlayerId)
            return Outcome.NotYourself;
        if (isAdmin && !await db.Users.AnyAsync(u => u.Id == id, ct))
            return Outcome.NeedsAccount;

        player.IsAdmin = isAdmin;
        await db.SaveChangesAsync(ct);
        roles.Forget(id);
        return Outcome.Done;
    }

    public async Task<Outcome> Delete(Guid id, CancellationToken ct)
    {
        if (id == identity.CurrentPlayerId)
            return Outcome.NotYourself;
        if (!await players.Delete(id))
            return Outcome.NotFound;

        identity.ForgetTouch(id);
        roles.Forget(id);
        return Outcome.Done;
    }

    private async Task<Dictionary<Guid, AdminPlayerDto>> Describe(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        var rows = await db.Players.AsNoTracking().Where(p => ids.Contains(p.Id)).ToListAsync(ct);
        var accounts = (await db.Users.Where(u => ids.Contains(u.Id)).Select(u => u.Id).ToListAsync(ct)).ToHashSet();
        var grids = (await db.AnimeGridOwners.Where(o => ids.Contains(o.OwnerId))
                .GroupBy(o => o.OwnerId)
                .Select(g => new { Id = g.Key, Played = g.Count(), Finished = g.Count(o => o.AnimeGrid.FinishedAt != null) })
                .ToListAsync(ct))
            .ToDictionary(g => g.Id);
        var passkeys = (await db.UserPasskeys.Where(p => ids.Contains(p.UserId))
                .GroupBy(p => p.UserId).Select(g => new { Id = g.Key, Count = g.Count() }).ToListAsync(ct))
            .ToDictionary(p => p.Id, p => p.Count);
        var logins = (await db.UserLogins.Where(l => ids.Contains(l.UserId))
                .Select(l => new { l.UserId, l.LoginProvider }).ToListAsync(ct))
            .ToLookup(l => l.UserId, l => l.LoginProvider);
        var discord = (await db.DiscordLinks.Where(l => ids.Contains(l.PlayerId))
                .Select(l => new { l.PlayerId, l.Username }).ToListAsync(ct))
            .ToDictionary(l => l.PlayerId, l => l.Username);
        var me = identity.CurrentPlayerId;

        return rows.ToDictionary(p => p.Id, p => new AdminPlayerDto(
            p.Id,
            p.DisplayName,
            accounts.Contains(p.Id),
            p.IsAdmin,
            p.Id == me,
            p.CreatedAt,
            p.LastSeenAt,
            grids.TryGetValue(p.Id, out var g) ? g.Played : 0,
            g?.Finished ?? 0,
            passkeys.GetValueOrDefault(p.Id),
            logins[p.Id].Order().ToArray(),
            discord.GetValueOrDefault(p.Id)));
    }

    private async Task<int> CountSince<T>(IQueryable<T> query, Expression<Func<T, DateTimeOffset>> at,
        DateTimeOffset since, CancellationToken ct)
    {
        var times = query.Select(at);
        if (IsSqlite)
            return (await times.ToListAsync(ct)).Count(t => t >= since);
        return await times.CountAsync(t => t >= since, ct);
    }
}
