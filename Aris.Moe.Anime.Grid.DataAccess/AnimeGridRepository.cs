using Aris.Moe.Anime.Grid.Core;
using Aris.Moe.Anime.Grid.Core.Anime;
using Aris.Moe.Anime.Grid.Core.Grid;
using Aris.Moe.Anime.Grid.DataAccess.Models;
using Microsoft.EntityFrameworkCore;

namespace Aris.Moe.Anime.Grid.DataAccess;

public class AnimeGridRepository(GridDbContext db, IGridRepository gridRepository, IAnimeRepository animeRepository) : IAnimeGridRepository
{
    public async Task Insert(Guid ownerId, AnimeGrid grid)
    {
        var dbGrid = new DbAnimeGrid
        {
            Id = grid.Id,
            GridDefinitionId = grid.GridDefinition.Id
        };

        db.AnimeGrids.Add(dbGrid);
        
        db.AnimeGridOwners.Add(new DbAnimeGridOwner
        {
            AnimeGridId = grid.Id,
            OwnerId = ownerId
        });

        await AddEntries(grid);

        await db.SaveChangesAsync();
    }

    public async Task Update(AnimeGrid grid)
    {
        var dbGrid = new DbAnimeGrid
        {
            Id = grid.Id,
            GridDefinitionId = grid.GridDefinition.Id
        };

        var existing = await db.AnimeGrids
            .Include(g => g.Entries)
            .FirstOrDefaultAsync(g => g.Id == grid.Id);

        if (existing == null)
        {
            return;
        }

        db.Entry(existing).CurrentValues.SetValues(dbGrid);
        
        db.AnimeGridEntries.RemoveRange(existing.Entries);

        await AddEntries(grid);

        await db.SaveChangesAsync();
    }

    private async Task AddEntries(AnimeGrid grid)
    {
        for (var i = 0; i < grid.Entries.Length; i++)
        {
            var entry = grid.Entries[i];
            if (entry == null)
            {
                continue;
            }

            // Ensure the anime exists in the DB (only the ID)
            if (await db.Animes.FindAsync(entry.Id) == null)
            {
                db.Animes.Add(new DbAnimeInfo { Id = entry.Id });
            }

            db.AnimeGridEntries.Add(new DbAnimeGridEntry
            {
                AnimeGridId = grid.Id,
                Index = i,
                AnimeInfoId = entry.Id
            });
        }
    }

    public async Task<AnimeGrid?> Get(Guid id)
    {
        var dbGrid = await db.AnimeGrids
            .Include(g => g.Entries)
            .Include(g => g.Owner)
            .FirstOrDefaultAsync(g => g.Id == id);

        if (dbGrid == null || dbGrid.Owner == null)
        {
            return null;
        }

        var gridDefinition = await gridRepository.Get(dbGrid.GridDefinitionId);
        if (gridDefinition == null)
        {
            return null;
        }

        var animes = (await animeRepository.GetAll()).ToDictionary(a => a.Id);

        return Map(dbGrid, gridDefinition, animes);
    }

    public async Task<IEnumerable<AnimeGrid>> Get(Guid ownerId, Guid gridDefinitionId)
    {
        var dbGrids = await db.AnimeGrids
            .Include(g => g.Entries)
            .Include(g => g.Owner)
            .Where(g => g.Owner.OwnerId == ownerId && g.GridDefinitionId == gridDefinitionId)
            .ToListAsync();

        if (dbGrids.Count == 0)
        {
            return [];
        }

        var gridDefinition = await gridRepository.Get(gridDefinitionId);
        if (gridDefinition == null)
        {
            return [];
        }

        var animes = (await animeRepository.GetAll()).ToDictionary(a => a.Id);

        return dbGrids.Select(g => Map(g, gridDefinition, animes)).OfType<AnimeGrid>();
    }

    private static AnimeGrid Map(DbAnimeGrid dbGrid, GridDefinition gridDefinition, Dictionary<int, AnimeInfo> animes)
    {
        var entries = new AnimeInfo?[gridDefinition.Slots];
        foreach (var dbEntry in dbGrid.Entries)
        {
            entries[dbEntry.Index] = animes.TryGetValue(dbEntry.AnimeInfoId, out var anime)
                ? anime
                : AnimeInfo.UnresolveAbleAnime;
        }

        return new AnimeGrid(dbGrid.Id, gridDefinition, entries);
    }
}
