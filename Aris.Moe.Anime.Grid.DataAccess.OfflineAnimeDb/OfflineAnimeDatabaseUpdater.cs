using System.Text.Json;
using Aris.Moe.Anime.Grid.Core;
using FluentResults;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.DataAccess.OfflineAnimeDb;

/// <summary>
/// Downloads new releases of the anime-offline-database. A download goes to a temp file, is validated, then moved over
/// the live file in one step, and the repository is told to reload. The release tag is stored next to the file so a
/// restart doesn't download again.
/// </summary>
public class OfflineAnimeDatabaseUpdater : IOfflineAnimeDatabaseUpdater
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IOptionsMonitor<OfflineAnimeOptions> _options;
    private readonly IAnimeRepository _repository;
    private readonly ILogger<OfflineAnimeDatabaseUpdater> _logger;

    public OfflineAnimeDatabaseUpdater(
        IServiceScopeFactory scopeFactory,
        IOptionsMonitor<OfflineAnimeOptions> options,
        IAnimeRepository repository,
        ILogger<OfflineAnimeDatabaseUpdater> logger)
    {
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

            var validation = await Validate(tempPath, _options.CurrentValue.MinimumEntries, ct);
            if (validation.IsFailed)
            {
                TryDelete(tempPath);
                _logger.LogWarning("Discarding downloaded release {TagName}: {Errors}", info.TagName,
                    string.Join("; ", validation.Errors.Select(e => e.Message)));
                return validation;
            }

            File.Move(tempPath, filePath, overwrite: true);
            await _repository.Reload(ct);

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
    /// A valid file has a metadata object on the first line and at least <paramref name="minimumEntries"/> anime after it.
    /// </summary>
    public static async Task<Result> Validate(string path, int minimumEntries, CancellationToken ct = default)
    {
        using var reader = new StreamReader(path);

        var first = await reader.ReadLineAsync(ct);
        if (string.IsNullOrWhiteSpace(first))
            return Result.Fail("The file is empty.");

        try
        {
            using var metadata = JsonDocument.Parse(first);
            if (metadata.RootElement.ValueKind != JsonValueKind.Object || metadata.RootElement.TryGetProperty("sources", out _))
                return Result.Fail("The first line is not the metadata object.");
        }
        catch (JsonException)
        {
            return Result.Fail("The first line is not valid JSON.");
        }

        var parsed = 0;
        while (parsed < minimumEntries && await reader.ReadLineAsync(ct) is { } line)
        {
            if (string.IsNullOrWhiteSpace(line))
                continue;

            try
            {
                if (JsonSerializer.Deserialize<OfflineAnime>(line, OfflineAnimeRepository.JsonOptions) != null)
                    parsed++;
            }
            catch (JsonException)
            {
                // A broken line is tolerated as long as enough lines parse.
            }
        }

        return parsed >= minimumEntries
            ? Result.Ok()
            : Result.Fail($"Only {parsed} entries could be parsed, expected at least {minimumEntries}.");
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
