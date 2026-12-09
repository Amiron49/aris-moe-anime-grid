using Aris.Moe.Anime.Grid.Core.Alerts;
using FluentResults;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.DataAccess.OfflineAnimeDb;

/// <summary>
/// Downloads new releases of the anime-offline-database. A download goes to a temp file, which the repository loads and
/// checks in full (see <see cref="OfflineAnimeRepository.Install"/>); only if every check passes does it replace the live
/// file and the data in use. Any failure leaves both as they were, and the next scheduled check tries again. The release
/// tag is stored next to the file so a restart doesn't download again.
/// </summary>
public class OfflineAnimeDatabaseUpdater : IOfflineAnimeDatabaseUpdater
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IOptionsMonitor<OfflineAnimeOptions> _options;
    private readonly OfflineAnimeRepository _repository;
    private readonly ILogger<OfflineAnimeDatabaseUpdater> _logger;
    private readonly IAlerts? _alerts;
    private readonly TimeProvider _time;

    public OfflineAnimeDatabaseUpdater(
        IServiceScopeFactory scopeFactory,
        IOptionsMonitor<OfflineAnimeOptions> options,
        OfflineAnimeRepository repository,
        ILogger<OfflineAnimeDatabaseUpdater> logger,
        IAlerts? alerts = null,
        TimeProvider? time = null)
    {
        _alerts = alerts;
        _time = time ?? TimeProvider.System;
        _scopeFactory = scopeFactory;
        _options = options;
        _repository = repository;
        _logger = logger;
    }

    public static string TagFilePath(string filePath) => filePath + ".tag";

    public async Task<Result> Update(CancellationToken ct = default)
    {
        var filePath = _options.CurrentValue.FilePath;
        var tempPath = filePath + ".tmp";

        try
        {
            _logger.LogDebug("Checking for new offline anime database release...");

            using var scope = _scopeFactory.CreateScope();
            var downloader = scope.ServiceProvider.GetRequiredService<IOfflineAnimeDatabaseDownloader>();

            var infoResult = await downloader.GetLatestReleaseInfo();
            if (infoResult.IsFailed)
                return infoResult.ToResult();

            var info = infoResult.Value;
            WarnIfStale(info);
            var currentTag = await ReadTag(filePath);
            if (info.TagName == currentTag && File.Exists(filePath))
            {
                _logger.LogDebug("No new release found. Current tag: {TagName}", currentTag);
                return Result.Ok();
            }

            _logger.LogInformation("New release found: {TagName}. Downloading...", info.TagName);

            var downloadResult = await downloader.Download(info.DownloadUrl);
            if (downloadResult.IsFailed)
                return downloadResult.ToResult();

            var directory = Path.GetDirectoryName(Path.GetFullPath(filePath));
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            await using (var stream = downloadResult.Value)
            await using (var fileStream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 4096, useAsync: true))
            {
                await stream.CopyToAsync(fileStream, ct);
            }

            var installed = await _repository.Install(tempPath, ct);
            if (installed.IsFailed)
            {
                TryDelete(tempPath);
                _logger.LogWarning("Discarding downloaded release {TagName}, keeping the data in use: {Errors}", info.TagName,
                    string.Join("; ", installed.Errors.Select(e => e.Message)));
                return installed;
            }

            // Only once the new data is in use: if loading it fails (out of memory, say), the next check tries again.
            await File.WriteAllTextAsync(TagFilePath(filePath), info.TagName, ct);

            _logger.LogInformation("Successfully updated offline anime database to version {TagName}.", info.TagName);
            return Result.Ok();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            TryDelete(tempPath);
            throw;
        }
        catch (Exception ex)
        {
            TryDelete(tempPath);
            return Result.Fail(new Error("An error occurred while updating the offline anime database.").CausedBy(ex));
        }
    }

    /// <summary>
    /// The source repository may stop publishing without any error (manami-project did, in July 2026), so an old latest
    /// release is worth an alert of its own.
    /// </summary>
    private void WarnIfStale(RemoteReleaseInfo info)
    {
        if (info.PublishedAt is not { } publishedAt)
            return;

        var options = _options.CurrentValue;
        var age = _time.GetUtcNow() - publishedAt;
        if (options.StaleAfter <= TimeSpan.Zero || age <= options.StaleAfter)
            return;

        _logger.LogWarning("The latest anime-offline-database release {TagName} from {Repository} is {Days} days old.",
            info.TagName, options.Repository, (int)age.TotalDays);
        _alerts?.Raise(AlertKind.AnimeDatabaseStale,
            $"The latest anime-offline-database release ({info.TagName} from {options.Repository}) is {(int)age.TotalDays} days old. " +
            "The source may have stopped publishing; the data in use stays.");
    }

    private static async Task<string?> ReadTag(string filePath)
    {
        var tagPath = TagFilePath(filePath);
        return File.Exists(tagPath) ? (await File.ReadAllTextAsync(tagPath)).Trim() : null;
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (IOException)
        {
        }
    }
}
