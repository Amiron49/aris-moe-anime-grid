using FluentResults;

namespace Aris.Moe.Anime.Grid.DataAccess.OfflineAnimeDb;

public record RemoteReleaseInfo(string TagName, string DownloadUrl);

public interface IOfflineAnimeDatabaseDownloader
{
    Task<Result<Stream>> DownloadLatest();
    Task<Result<RemoteReleaseInfo>> GetLatestReleaseInfo();
    Task<Result<Stream>> Download(string downloadUrl);
}
