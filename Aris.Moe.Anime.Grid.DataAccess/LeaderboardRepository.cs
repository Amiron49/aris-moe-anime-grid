using Aris.Moe.Anime.Grid.Core.Players;
using Microsoft.EntityFrameworkCore;

namespace Aris.Moe.Anime.Grid.DataAccess;

public class LeaderboardRepository(GridDbContext db) : ILeaderboardRepository
{
    public async Task<IReadOnlyList<LeaderboardResult>> Results(DateOnly first, DateOnly last)
    {
        var rows = await (
                from challenge in db.DailyChallenges.AsNoTracking()
                where challenge.Date >= first && challenge.Date <= last
                join grid in db.AnimeGrids on challenge.GridDefinitionId equals grid.GridDefinitionId
                where grid.FinishedAt != null
                join player in db.Players on grid.Owner.OwnerId equals player.Id
                where player.DisplayName != null && db.Users.Any(u => u.Id == player.Id)
                select new
                {
                    player.Id,
                    player.DisplayName,
                    challenge.Date,
                    Score = grid.Entries.Sum(e => (int?)e.CellScore) ?? 0,
                    grid.GuessCount,
                    grid.FinishedAt
                })
            .ToListAsync();

        return rows.Select(r => new LeaderboardResult(r.Id, r.DisplayName!, r.Date, r.Score, r.GuessCount, r.FinishedAt!.Value))
            .ToList();
    }
}
