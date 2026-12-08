using Aris.Moe.Anime.Grid.Core;
using Aris.Moe.Anime.Grid.Core.Anime;
using Aris.Moe.Anime.Grid.Core.Grid;
using Aris.Moe.Anime.Grid.DataAccess.Models;
using Microsoft.EntityFrameworkCore;

namespace Aris.Moe.Anime.Grid.DataAccess;

public class AnimeGridRepository(
    GridDbContext db,
    IGridRepository gridRepository,
    IAnimeRepository animeRepository,
    TimeProvider timeProvider) : IAnimeGridRepository
{
    public async Task Insert(Guid ownerId, AnimeGrid grid)
    {
        var dbGrid = new DbAnimeGrid
        {
            Id = grid.Id,
            GridDefinitionId = grid.GridDefinition.Id,
            CreatedAt = timeProvider.GetUtcNow()
        };
        CopyState(grid, dbGrid);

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
        var existing = await db.AnimeGrids
            .Include(g => g.Entries)
            .FirstOrDefaultAsync(g => g.Id == grid.Id);

        if (existing == null)
            return;

        CopyState(grid, existing);

        db.AnimeGridEntries.RemoveRange(existing.Entries);

        await AddEntries(grid);

        await db.SaveChangesAsync();
    }

    public async Task AddGuess(Guid animeGridId, GuessOutcome guess, DateTimeOffset at)
    {
        db.Guesses.Add(new DbGuess
        {
            AnimeGridId = animeGridId,
            CellIndex = guess.Index,
            AnimeId = guess.Anime.Id,
            IsCorrect = guess.Correct,
            CreatedAt = at
        });
        await db.SaveChangesAsync();
    }

    private static void CopyState(AnimeGrid grid, DbAnimeGrid dbGrid)
    {
        dbGrid.GuessCount = grid.GuessCount;
        dbGrid.GaveUp = grid.GaveUp;
        dbGrid.FinishedAt = grid.FinishedAt;
    }

    private async Task AddEntries(AnimeGrid grid)
    {
        for (var i = 0; i < grid.Entries.Length; i++)
        {
            var entry = grid.Entries[i];
            if (entry == null)
                continue;

            // Ensure the anime exists in the DB (only the ID)
            if (await db.Animes.FindAsync(entry.Id) == null)
                db.Animes.Add(new DbAnimeInfo { Id = entry.Id });

            db.AnimeGridEntries.Add(new DbAnimeGridEntry
            {
                AnimeGridId = grid.Id,
                Index = i,
                AnimeInfoId = entry.Id,
                CellScore = grid.CellScores[i] ?? 0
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
            return null;

        var gridDefinition = await gridRepository.Get(dbGrid.GridDefinitionId);
        if (gridDefinition == null)
            return null;

        return await Map(dbGrid, gridDefinition);
    }

    public async Task<IEnumerable<AnimeGrid>> Get(Guid ownerId, Guid gridDefinitionId)
    {
        var dbGrids = await db.AnimeGrids
            .Include(g => g.Entries)
            .Include(g => g.Owner)
            .Where(g => g.Owner.OwnerId == ownerId && g.GridDefinitionId == gridDefinitionId)
            .ToListAsync();

        if (dbGrids.Count == 0)
            return [];

        var gridDefinition = await gridRepository.Get(gridDefinitionId);
        if (gridDefinition == null)
            return [];

        var result = new List<AnimeGrid>();
        foreach (var dbGrid in dbGrids)
            result.Add(await Map(dbGrid, gridDefinition));
        return result;
    }

    public async Task<SharedGrid?> GetShared(Guid id)
    {
        var info = await db.AnimeGrids
            .Where(g => g.Id == id)
            .Select(g => new
            {
                g.Owner.OwnerId,
                Date = db.DailyChallenges.Where(d => d.GridDefinitionId == g.GridDefinitionId)
                    .Select(d => (DateOnly?)d.Date).FirstOrDefault(),
                Name = db.Players.Where(p => p.Id == g.Owner.OwnerId && db.Users.Any(u => u.Id == p.Id))
                    .Select(p => p.DisplayName).FirstOrDefault()
            })
            .FirstOrDefaultAsync();
        if (info?.Date is not { } date)
            return null;

        var grid = await Get(id);
        return grid is { IsFinished: true } ? new SharedGrid(grid, date, info.OwnerId, info.Name) : null;
    }

    private async Task<AnimeGrid> Map(DbAnimeGrid dbGrid, GridDefinition gridDefinition)
    {
        var entries = new AnimeInfo?[gridDefinition.Slots];
        var scores = new int?[gridDefinition.Slots];
        foreach (var dbEntry in dbGrid.Entries)
        {
            if (dbEntry.Index < 0 || dbEntry.Index >= entries.Length)
                continue;

            var anime = await animeRepository.Get(dbEntry.AnimeInfoId);
            // An anime that disappeared after a data update shows as a placeholder worth 0.
            entries[dbEntry.Index] = anime ?? AnimeInfo.UnresolveAbleAnime;
            scores[dbEntry.Index] = anime == null ? 0 : dbEntry.CellScore;
        }

        return new AnimeGrid(dbGrid.Id, gridDefinition, entries, scores, dbGrid.GuessCount, dbGrid.GaveUp, dbGrid.FinishedAt);
    }
}
