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
        var existing = await db.GridDefinitions.FindAsync(grid.Id);
        var dbGrid = new DbGridDefinition
        {
            Id = grid.Id,
            CreatedAt = existing?.CreatedAt ?? timeProvider.GetUtcNow(),
            ColumnsJson = JsonSerializer.Serialize(grid.Columns.Select(serializer.Serialize)),
            RowsJson = JsonSerializer.Serialize(grid.Rows.Select(serializer.Serialize))
        };

        if (existing != null)
        {
            db.Entry(existing).CurrentValues.SetValues(dbGrid);
        }
        else
        {
            db.GridDefinitions.Add(dbGrid);
        }

        await db.SaveChangesAsync();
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
