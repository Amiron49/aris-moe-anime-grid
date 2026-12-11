using System.Text.Json;
using System.Text.Json.Nodes;
using Aris.Moe.Anime.Grid.Core.Grid;
using Aris.Moe.Anime.Grid.DataAccess.Models;
using Microsoft.EntityFrameworkCore;

namespace Aris.Moe.Anime.Grid.DataAccess;

public class GridRepository(GridDbContext db, AnimeRestrictionSerializer serializer, TimeProvider timeProvider) : IGridRepository
{
    public async Task Save(GridDefinition grid)
    {
        await Stage(grid);
        await db.SaveChangesAsync();
    }

    private async Task Stage(GridDefinition grid)
    {
        var existing = await db.GridDefinitions.FindAsync(grid.Id);
        var dbGrid = new DbGridDefinition
        {
            Id = grid.Id,
            CreatedAt = existing?.CreatedAt ?? timeProvider.GetUtcNow(),
            ColumnsJson = JsonSerializer.Serialize(grid.Columns.Select(serializer.Serialize)),
            RowsJson = JsonSerializer.Serialize(grid.Rows.Select(serializer.Serialize))
        };

        if (existing != null)
            db.Entry(existing).CurrentValues.SetValues(dbGrid);
        else
            db.GridDefinitions.Add(dbGrid);
    }

    public async Task<GridDefinition?> Get(Guid id)
    {
        var dbGrid = await db.GridDefinitions.FindAsync(id);
        return dbGrid == null ? null : Map(dbGrid);
    }

    public async Task<GridDefinition?> GetByDate(DateOnly date)
    {
        var dbGrid = await db.DailyChallenges
            .Where(x => x.Date == date)
            .Select(x => x.GridDefinition)
            .FirstOrDefaultAsync();

        return dbGrid == null ? null : Map(dbGrid);
    }

    public async Task<bool> AssignToDate(Guid gridId, DateOnly date)
    {
        if (await db.DailyChallenges.AnyAsync(x => x.Date == date || x.GridDefinitionId == gridId))
            return false;

        var challenge = new DbDailyChallenge { Date = date, GridDefinitionId = gridId };
        db.DailyChallenges.Add(challenge);
        try
        {
            await db.SaveChangesAsync();
            return true;
        }
        catch (DbUpdateException)
        {
            // Someone else assigned the date at the same time.
            db.Entry(challenge).State = EntityState.Detached;
            return false;
        }
    }

    public Task<bool> HasBeenPlayed(Guid gridDefinitionId) =>
        db.AnimeGrids.AnyAsync(g => g.GridDefinitionId == gridDefinitionId);

    public Task<int> CountPlays(Guid gridDefinitionId) =>
        db.AnimeGrids.CountAsync(g => g.GridDefinitionId == gridDefinitionId);

    public async Task<int> ReplaceForDate(DateOnly date, GridDefinition grid, bool force = false)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();

        var challenge = await db.DailyChallenges.FirstOrDefaultAsync(x => x.Date == date);
        var plays = challenge == null ? 0 : await CountPlays(challenge.GridDefinitionId);
        if (plays > 0 && !force)
            throw new GridAlreadyPlayedException(date);

        await Stage(grid);

        if (challenge == null)
        {
            db.DailyChallenges.Add(new DbDailyChallenge { Date = date, GridDefinitionId = grid.Id });
        }
        else
        {
            var oldGridId = challenge.GridDefinitionId;
            db.DailyChallenges.Remove(challenge);
            await db.SaveChangesAsync();

            db.DailyChallenges.Add(new DbDailyChallenge { Date = date, GridDefinitionId = grid.Id });

            // An unplayed old grid is no longer needed. A played one stays with its plays, just without a date.
            if (plays == 0 && await db.GridDefinitions.FindAsync(oldGridId) is { } oldGrid)
                db.GridDefinitions.Remove(oldGrid);
        }

        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return plays;
    }

    public async Task<IReadOnlyList<IAnimeRestriction>> GetRestrictionsUsedBetween(DateOnly from, DateOnly to, DateOnly? except = null)
    {
        var schedule = await GetSchedule(from, to);
        return schedule
            .Where(s => s.Date != except)
            .SelectMany(s => s.Grid.Restrictions)
            .ToList();
    }

    public async Task<IReadOnlyList<ScheduledGrid>> GetSchedule(DateOnly from, DateOnly to)
    {
        var rows = await db.DailyChallenges
            .Where(x => x.Date >= from && x.Date <= to)
            .OrderBy(x => x.Date)
            .Select(x => new { x.Date, x.GridDefinition })
            .ToListAsync();

        return rows.Select(r => new ScheduledGrid(r.Date, Map(r.GridDefinition))).ToList();
    }

    public async Task<UnlistedGrid> SaveUnlisted(GridDefinition grid, string? name)
    {
        await Stage(grid);
        var unlisted = new DbUnlistedGrid
        {
            GridDefinitionId = grid.Id,
            Token = Guid.NewGuid(),
            CreatedAt = timeProvider.GetUtcNow(),
            Name = CleanName(name)
        };
        db.UnlistedGrids.Add(unlisted);
        await db.SaveChangesAsync();
        return new UnlistedGrid(unlisted.Token, grid, unlisted.CreatedAt, unlisted.Name);
    }

    public async Task<bool> RenameUnlisted(Guid gridDefinitionId, string? name) =>
        await db.UnlistedGrids.Where(u => u.GridDefinitionId == gridDefinitionId)
            .ExecuteUpdateAsync(u => u.SetProperty(x => x.Name, CleanName(name))) > 0;

    private static string? CleanName(string? name) => string.IsNullOrWhiteSpace(name) ? null : name.Trim();

    public async Task<UnlistedGrid?> GetUnlisted(Guid token)
    {
        var row = await db.UnlistedGrids.AsNoTracking()
            .Include(u => u.GridDefinition)
            .FirstOrDefaultAsync(u => u.Token == token);
        return row == null ? null : new UnlistedGrid(row.Token, Map(row.GridDefinition), row.CreatedAt, row.Name);
    }

    public async Task<IReadOnlyList<UnlistedGrid>> ListUnlisted()
    {
        // SQLite can't sort by DateTimeOffset in a query, so the newest-first order is applied in memory.
        var rows = await db.UnlistedGrids.AsNoTracking()
            .Include(u => u.GridDefinition)
            .ToListAsync();
        return rows.OrderByDescending(r => r.CreatedAt)
            .Select(r => new UnlistedGrid(r.Token, Map(r.GridDefinition), r.CreatedAt, r.Name))
            .ToList();
    }

    public async Task<bool> DeleteUnlisted(Guid gridDefinitionId)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var row = await db.UnlistedGrids.FirstOrDefaultAsync(u => u.GridDefinitionId == gridDefinitionId);
        if (row == null)
            return false;

        db.UnlistedGrids.Remove(row);
        if (!await HasBeenPlayed(gridDefinitionId) && await db.GridDefinitions.FindAsync(gridDefinitionId) is { } grid)
            db.GridDefinitions.Remove(grid);

        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return true;
    }

    public async Task<TemporaryGrid> SaveTemporary(GridDefinition grid, TemporaryGridKind kind, Guid? ownerId,
        TimeSpan lifetime)
    {
        await Stage(grid);
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var row = new DbTemporaryGrid
        {
            GridDefinitionId = grid.Id,
            Kind = kind,
            Token = Guid.NewGuid(),
            OwnerId = ownerId,
            CreatedAt = now,
            ExpiresAt = now + lifetime
        };
        db.TemporaryGrids.Add(row);
        await db.SaveChangesAsync();
        return ToTemporary(row, grid);
    }

    public Task<TemporaryGrid?> GetTemporary(Guid gridDefinitionId, TemporaryGridKind kind) =>
        FindTemporary(t => t.GridDefinitionId == gridDefinitionId && t.Kind == kind);

    public Task<TemporaryGrid?> GetTemporaryByToken(Guid token, TemporaryGridKind kind) =>
        FindTemporary(t => t.Token == token && t.Kind == kind);

    private async Task<TemporaryGrid?> FindTemporary(System.Linq.Expressions.Expression<Func<DbTemporaryGrid, bool>> match)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var row = await db.TemporaryGrids.AsNoTracking()
            .Include(t => t.GridDefinition)
            .Where(match)
            .FirstOrDefaultAsync(t => t.ExpiresAt > now);
        return row == null ? null : ToTemporary(row, Map(row.GridDefinition));
    }

    public async Task<IReadOnlyList<TemporaryGrid>> ListTemporary(Guid ownerId, TemporaryGridKind kind)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var rows = await db.TemporaryGrids.AsNoTracking()
            .Include(t => t.GridDefinition)
            .Where(t => t.OwnerId == ownerId && t.Kind == kind && t.ExpiresAt > now)
            .OrderByDescending(t => t.CreatedAt)
            .ToListAsync();
        return rows.Select(r => ToTemporary(r, Map(r.GridDefinition))).ToList();
    }

    public Task<int> CountTemporary(TemporaryGridKind kind, Guid? ownerId = null)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var rows = db.TemporaryGrids.Where(t => t.Kind == kind && t.ExpiresAt > now);
        if (ownerId != null)
            rows = rows.Where(t => t.OwnerId == ownerId);
        return rows.CountAsync();
    }

    public async Task<bool> KeepTemporary(Guid gridDefinitionId) =>
        await db.TemporaryGrids.Where(t => t.GridDefinitionId == gridDefinitionId).ExecuteDeleteAsync() > 0;

    public async Task<int> DeleteExpiredTemporary(int batchSize, CancellationToken ct = default)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var expired = await db.TemporaryGrids
            .Where(t => t.ExpiresAt <= now)
            .OrderBy(t => t.ExpiresAt)
            .Select(t => t.GridDefinitionId)
            .Take(batchSize)
            .ToListAsync(ct);
        if (expired.Count == 0)
            return 0;

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // The database deletes the plays (and their cells and guesses) and the TemporaryGrids rows with the grid. A
        // grid that also became a day's or a special grid is never deleted; it only loses its expiry.
        await db.GridDefinitions
            .Where(g => expired.Contains(g.Id)
                        && !db.DailyChallenges.Any(d => d.GridDefinitionId == g.Id)
                        && !db.UnlistedGrids.Any(u => u.GridDefinitionId == g.Id))
            .ExecuteDeleteAsync(ct);
        await db.TemporaryGrids.Where(t => expired.Contains(t.GridDefinitionId)).ExecuteDeleteAsync(ct);
        await transaction.CommitAsync(ct);
        return expired.Count;
    }

    private static TemporaryGrid ToTemporary(DbTemporaryGrid row, GridDefinition grid) =>
        new(row.Token, grid, row.Kind, row.OwnerId, Utc(row.CreatedAt), Utc(row.ExpiresAt));

    private static DateTimeOffset Utc(DateTime value) =>
        new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    private GridDefinition Map(DbGridDefinition dbGrid)
    {
        var columns = DeserializeRestrictions(dbGrid.ColumnsJson);
        var rows = DeserializeRestrictions(dbGrid.RowsJson);

        var pairs = columns.Zip(rows, (c, r) => (c, r)).ToArray();
        return new GridDefinition(dbGrid.Id, pairs);
    }

    private IAnimeRestriction[] DeserializeRestrictions(string json)
    {
        var nodes = JsonSerializer.Deserialize<JsonArray>(json)!;
        return nodes.Select(node => serializer.Deserialize(node!.AsObject())).ToArray();
    }
}
