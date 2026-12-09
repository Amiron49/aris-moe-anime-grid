using Aris.Moe.Anime.Grid.Core;
using Aris.Moe.Anime.Grid.Core.Anime;
using Aris.Moe.Anime.Grid.Core.Grid;
using Aris.Moe.Anime.Grid.Core.Players;
using Aris.Moe.Anime.Grid.DataAccess.Models;
using Microsoft.EntityFrameworkCore;

namespace Aris.Moe.Anime.Grid.DataAccess;

public class PlayerRepository(GridDbContext db, IGridRepository gridRepository, IAnimeRepository animeRepository)
    : IPlayerRepository
{
    public async Task Touch(Guid id, DateTimeOffset now, TimeSpan touchInterval)
    {
        var player = await db.Players.FindAsync(id);
        if (player == null)
        {
            db.Players.Add(new DbPlayer { Id = id, CreatedAt = now, LastSeenAt = now });
            try
            {
                await db.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                // Two first requests of the same new player raced; the other one created the row.
                db.ChangeTracker.Clear();
            }

            return;
        }

        if (now - player.LastSeenAt < touchInterval)
            return;

        player.LastSeenAt = now;
        await db.SaveChangesAsync();
    }

    public async Task<Player?> Get(Guid id)
    {
        var player = await db.Players.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
        return player == null ? null : ToPlayer(player);
    }

    public async Task<IReadOnlyList<PlayerGridSummary>> GetGrids(Guid id)
    {
        var rows = await (
                from grid in db.AnimeGrids.AsNoTracking().Include(g => g.Entries)
                where grid.Owner.OwnerId == id
                join challenge in db.DailyChallenges on grid.GridDefinitionId equals challenge.GridDefinitionId into daily
                from challenge in daily.DefaultIfEmpty()
                select new { Grid = grid, Date = challenge == null ? (DateOnly?)null : challenge.Date })
            .ToListAsync();

        var slots = new Dictionary<Guid, int>();
        var result = new List<PlayerGridSummary>();
        foreach (var row in rows)
        {
            if (!slots.TryGetValue(row.Grid.GridDefinitionId, out var count))
            {
                var definition = await gridRepository.Get(row.Grid.GridDefinitionId);
                count = definition?.Slots ?? 0;
                slots[row.Grid.GridDefinitionId] = count;
            }

            var scores = new int?[count];
            foreach (var entry in row.Grid.Entries.Where(e => e.Index >= 0 && e.Index < count))
                scores[entry.Index] = entry.CellScore;

            result.Add(new PlayerGridSummary(row.Grid.Id, row.Grid.GridDefinitionId, row.Date, row.Grid.CreatedAt,
                row.Grid.FinishedAt != null, row.Grid.GaveUp, row.Grid.GuessCount, scores));
        }

        return result;
    }

    public async Task<PlayerExport?> Export(Guid id)
    {
        var player = await db.Players.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
        var grids = await (
                from grid in db.AnimeGrids.AsNoTracking().Include(g => g.Entries).Include(g => g.Guesses)
                where grid.Owner.OwnerId == id
                join challenge in db.DailyChallenges on grid.GridDefinitionId equals challenge.GridDefinitionId into daily
                from challenge in daily.DefaultIfEmpty()
                select new { Grid = grid, Date = challenge == null ? (DateOnly?)null : challenge.Date })
            .ToListAsync();

        if (player == null && grids.Count == 0 && !await db.DiscordLinks.AnyAsync(l => l.PlayerId == id))
            return null;

        var exportGrids = new List<PlayerExportGrid>();
        foreach (var row in grids.OrderBy(r => r.Grid.CreatedAt))
        {
            var entries = new List<PlayerExportEntry>();
            foreach (var entry in row.Grid.Entries.OrderBy(e => e.Index))
            {
                var anime = await animeRepository.Get(entry.AnimeInfoId);
                entries.Add(new PlayerExportEntry(entry.Index, entry.AnimeInfoId, anime?.Title ?? "(no longer available)",
                    entry.CellScore));
            }

            exportGrids.Add(new PlayerExportGrid(row.Grid.Id, row.Date, row.Grid.CreatedAt, row.Grid.FinishedAt,
                row.Grid.GaveUp, row.Grid.GuessCount, entries.ToArray(),
                row.Grid.Guesses.OrderBy(g => g.CreatedAt)
                    .Select(g => new PlayerExportGuess(g.CellIndex, g.AnimeId, g.IsCorrect, g.CreatedAt)).ToArray()));
        }

        // A player from before the Players table existed has grids but no row.
        var exportPlayer = player != null
            ? ToPlayer(player)
            : new Player(id, grids.Min(r => r.Grid.CreatedAt), grids.Max(r => r.Grid.CreatedAt), false, null);

        var link = await db.DiscordLinks.AsNoTracking().FirstOrDefaultAsync(l => l.PlayerId == id);
        var discord = link == null
            ? null
            : new PlayerExportDiscord(link.DiscordUserId.ToString(), link.Username, link.LinkedAt,
                (await db.DiscordAutoposts.AsNoTracking().Where(a => a.PlayerId == id).Select(a => a.GuildId).ToListAsync())
                .Select(g => g.ToString()).ToArray());

        return new PlayerExport(exportPlayer, exportGrids.ToArray(), discord);
    }

    public async Task<bool> Delete(Guid id)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var grids = await DeleteGrids(db.AnimeGrids.Where(g => g.Owner.OwnerId == id));
        var accounts = await DeleteAccount(id);
        var discord = await DeleteDiscord([id]);
        var players = await db.Players.Where(p => p.Id == id).ExecuteDeleteAsync();
        await transaction.CommitAsync();
        return grids + accounts + discord + players > 0;
    }

    public async Task<MergeResult> Merge(Guid from, Guid into)
    {
        if (from == into)
            return new MergeResult(0, 0);

        var source = await GetGrids(from);
        var target = (await GetGrids(into))
            .GroupBy(g => g.GridDefinitionId)
            .ToDictionary(g => g.Key, g => g.First());

        var move = new List<Guid>();
        var drop = new List<Guid>();
        foreach (var grid in source)
        {
            if (!target.TryGetValue(grid.GridDefinitionId, out var existing))
            {
                move.Add(grid.GridId);
                target[grid.GridDefinitionId] = grid;
            }
            else if (MergeRules.Replaces(grid, existing))
            {
                move.Add(grid.GridId);
                drop.Add(existing.GridId);
                target[grid.GridDefinitionId] = grid;
            }
            else
            {
                drop.Add(grid.GridId);
            }
        }

        await using var transaction = await db.Database.BeginTransactionAsync();
        await DeleteGrids(db.AnimeGrids.Where(g => drop.Contains(g.Id)));
        if (move.Count > 0)
            await db.AnimeGridOwners.Where(o => move.Contains(o.AnimeGridId))
                .ExecuteUpdateAsync(o => o.SetProperty(x => x.OwnerId, into));

        // The account keeps the older "player since" date.
        var fromPlayer = await db.Players.AsNoTracking().FirstOrDefaultAsync(p => p.Id == from);
        var intoPlayer = await db.Players.FirstOrDefaultAsync(p => p.Id == into);
        if (fromPlayer != null && intoPlayer != null)
        {
            if (fromPlayer.CreatedAt < intoPlayer.CreatedAt)
                intoPlayer.CreatedAt = fromPlayer.CreatedAt;

            // The account's own pick wins; one made on this device before signing in isn't lost when there is none.
            intoPlayer.TitleLanguage ??= fromPlayer.TitleLanguage;
            await db.SaveChangesAsync();
        }

        // A Discord link moves to the account unless the account already has one.
        if (!await db.DiscordLinks.AnyAsync(l => l.PlayerId == into))
        {
            await db.DiscordLinks.Where(l => l.PlayerId == from)
                .ExecuteUpdateAsync(l => l.SetProperty(x => x.PlayerId, into));
            var targetGuilds = await db.DiscordAutoposts.Where(a => a.PlayerId == into).Select(a => a.GuildId).ToListAsync();
            await db.DiscordAutoposts.Where(a => a.PlayerId == from && !targetGuilds.Contains(a.GuildId))
                .ExecuteUpdateAsync(a => a.SetProperty(x => x.PlayerId, into));
        }

        await DeleteDiscord([from]);
        await DeleteAccount(from);
        await db.Players.Where(p => p.Id == from).ExecuteDeleteAsync();
        await transaction.CommitAsync();
        db.ChangeTracker.Clear();

        return new MergeResult(move.Count, source.Count - move.Count);
    }

    public async Task SetDisplayName(Guid id, string? displayName)
    {
        await db.Players.Where(p => p.Id == id)
            .ExecuteUpdateAsync(p => p.SetProperty(x => x.DisplayName, displayName));
    }

    public async Task SetTitleLanguage(Guid id, TitleLanguage titleLanguage)
    {
        await db.Players.Where(p => p.Id == id)
            .ExecuteUpdateAsync(p => p.SetProperty(x => x.TitleLanguage, titleLanguage));
    }

    public async Task<bool> IsDisplayNameTaken(string displayName, Guid except)
    {
        var lower = displayName.ToLower();
        return await db.Players.AnyAsync(p => p.Id != except && p.DisplayName != null && p.DisplayName.ToLower() == lower);
    }

    public async Task<int> DeleteInactive(DateTimeOffset cutoff, CancellationToken ct = default)
    {
        // SQLite can't compare DateTimeOffset in queries, so the cutoff check runs on the loaded rows.
        var candidates = await db.Players.AsNoTracking()
            .Where(p => !p.IsAdmin && !db.Users.Any(u => u.Id == p.Id))
            .Select(p => new { p.Id, p.LastSeenAt })
            .ToListAsync(ct);

        var inactive = candidates.Where(p => p.LastSeenAt < cutoff).Select(p => p.Id).ToList();
        foreach (var batch in inactive.Chunk(500))
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await DeleteGrids(db.AnimeGrids.Where(g => batch.Contains(g.Owner.OwnerId)), ct);
            await DeleteDiscord(batch, ct);
            await db.Players.Where(p => batch.Contains(p.Id)).ExecuteDeleteAsync(ct);
            await transaction.CommitAsync(ct);
        }

        return inactive.Count;
    }

    /// <summary>
    /// Deletes Discord links and autopost settings of these players.
    /// </summary>
    private async Task<int> DeleteDiscord(IReadOnlyCollection<Guid> ids, CancellationToken ct = default)
    {
        await db.DiscordAutoposts.Where(a => ids.Contains(a.PlayerId)).ExecuteDeleteAsync(ct);
        return await db.DiscordLinks.Where(l => ids.Contains(l.PlayerId)).ExecuteDeleteAsync(ct);
    }

    /// <summary>
    /// Deletes the account of a player with its passkeys and external logins.
    /// </summary>
    private async Task<int> DeleteAccount(Guid id)
    {
        await db.UserPasskeys.Where(p => p.UserId == id).ExecuteDeleteAsync();
        await db.UserLogins.Where(l => l.UserId == id).ExecuteDeleteAsync();
        await db.UserClaims.Where(c => c.UserId == id).ExecuteDeleteAsync();
        await db.UserTokens.Where(t => t.UserId == id).ExecuteDeleteAsync();
        return await db.Users.Where(u => u.Id == id).ExecuteDeleteAsync();
    }

    /// <summary>
    /// Deletes grids with their entries, guesses and owner rows, without relying on database cascades.
    /// </summary>
    private async Task<int> DeleteGrids(IQueryable<DbAnimeGrid> grids, CancellationToken ct = default)
    {
        var ids = await grids.Select(g => g.Id).ToListAsync(ct);
        if (ids.Count == 0)
            return 0;

        await db.Guesses.Where(g => ids.Contains(g.AnimeGridId)).ExecuteDeleteAsync(ct);
        await db.AnimeGridEntries.Where(e => ids.Contains(e.AnimeGridId)).ExecuteDeleteAsync(ct);
        await db.AnimeGridOwners.Where(o => ids.Contains(o.AnimeGridId)).ExecuteDeleteAsync(ct);
        return await db.AnimeGrids.Where(g => ids.Contains(g.Id)).ExecuteDeleteAsync(ct);
    }

    private static Player ToPlayer(DbPlayer p) =>
        new(p.Id, p.CreatedAt, p.LastSeenAt, p.IsAdmin, p.DisplayName, p.TitleLanguage);
}
