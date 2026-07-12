using FluentResults;

namespace Aris.Moe.Anime.Grid.DataAccess.OfflineAnimeDb;

public interface IOfflineAnimeDatabaseUpdater
{
    Task<Result> Update(CancellationToken ct = default);
}
