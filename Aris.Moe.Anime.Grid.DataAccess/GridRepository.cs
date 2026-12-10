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

    public async Task SaveCustom(GridDefinition grid, string? name)
    {
        await Stage(grid);
        db.CustomGrids.Add(new DbCustomGrid
        {
            GridDefinitionId = grid.Id,
            Name = string.IsNullOrWhiteSpace(name) ? null : name.Trim(),
            CreatedAt = timeProvider.GetUtcNow()
        });
        await db.SaveChangesAsync();
    }

    public async Task<CustomGrid?> GetCustom(Guid id)
    {
        var row = await db.CustomGrids.AsNoTracking()
            .Where(c => c.GridDefinitionId == id)
            .Select(c => new { c.Name, c.CreatedAt, c.GridDefinition })
            .FirstOrDefaultAsync();
        return row == null ? null : new CustomGrid(Map(row.GridDefinition), row.Name, row.CreatedAt);
    }

    public async Task<IReadOnlyList<CustomGrid>> ListCustom()
    {
        var rows = await db.CustomGrids.AsNoTracking()
            .Select(c => new { c.Name, c.CreatedAt, c.GridDefinition })
            .ToListAsync();
        // SQLite can't order by DateTimeOffset, so the (few) custom grids are sorted here.
        return rows.OrderByDescending(r => r.CreatedAt)
            .Select(r => new CustomGrid(Map(r.GridDefinition), r.Name, r.CreatedAt))
            .ToList();
    }

    public async Task<bool> DeleteCustom(Guid id)
    {
        var custom = await db.CustomGrids.FindAsync(id);
        if (custom == null)
            return false;

        db.CustomGrids.Remove(custom);
        // An unplayed grid is no longer needed. A played one stays with its plays, just without a link.
        if (!await HasBeenPlayed(id) && await db.GridDefinitions.FindAsync(id) is { } grid)
            db.GridDefinitions.Remove(grid);
        await db.SaveChangesAsync();
        return true;
    }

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
