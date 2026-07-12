using FluentResults;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.DataAccess.OfflineAnimeDb;

public class OfflineAnimeDatabaseUpdater : IOfflineAnimeDatabaseUpdater
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IOptionsMonitor<OfflineAnimeOptions> _options;
    private readonly ILogger<OfflineAnimeDatabaseUpdater> _logger;
    private string? _lastTagName;

    public OfflineAnimeDatabaseUpdater(
        IServiceScopeFactory scopeFactory,
        IOptionsMonitor<OfflineAnimeOptions> options,
        ILogger<OfflineAnimeDatabaseUpdater> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options;
        _logger = logger;
    }

    public async Task<Result> Update(CancellationToken ct = default)
    {
        try
        {
            _logger.LogDebug("Checking for new offline anime database release...");

            using var scope = _scopeFactory.CreateScope();
            var downloader = scope.ServiceProvider.GetRequiredService<IOfflineAnimeDatabaseDownloader>();

            var infoResult = await downloader.GetLatestReleaseInfo();
            if (infoResult.IsFailed)
            {
                return infoResult.ToResult();
            }

            var info = infoResult.Value;
            if (info.TagName == _lastTagName && File.Exists(_options.CurrentValue.FilePath))
            {
                _logger.LogDebug("No new release found. Current tag: {TagName}", _lastTagName);
                return Result.Ok();
            }

            _logger.LogInformation("New release found: {TagName}. Downloading...", info.TagName);

            var downloadResult = await downloader.Download(info.DownloadUrl);
            if (downloadResult.IsFailed)
            {
                return downloadResult.ToResult();
            }

            var filePath = _options.CurrentValue.FilePath;
            var directory = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            await using (var stream = downloadResult.Value)
            await using (var fileStream = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.None, 4096, useAsync: true))
            {
                await stream.CopyToAsync(fileStream, ct);
            }

            _lastTagName = info.TagName;
            _logger.LogInformation("Successfully updated offline anime database to version {TagName}.", info.TagName);
            
            return Result.Ok();
        }
        catch (Exception ex)
        {
            return Result.Fail(new Error("An error occurred while updating the offline anime database.").CausedBy(ex));
        }
    }
}
