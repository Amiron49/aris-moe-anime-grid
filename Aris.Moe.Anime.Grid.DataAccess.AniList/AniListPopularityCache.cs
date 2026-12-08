using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.DataAccess.AniList;

/// <summary>
/// Short-lived file cache of the popularity list so a restart doesn't refetch from AniList.
/// The file is overwritten on every refresh and ignored once older than <see cref="AniListOptions.CacheMaxAge"/>.
/// </summary>
public class AniListPopularityCache(
    IOptionsMonitor<AniListOptions> options,
    TimeProvider timeProvider,
    ILogger<AniListPopularityCache> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = false };

    public async Task<AniListPopularitySnapshot?> TryLoad(CancellationToken ct = default)
    {
        var o = options.CurrentValue;
        if (string.IsNullOrWhiteSpace(o.CacheFilePath) || !File.Exists(o.CacheFilePath))
            return null;

        try
        {
            await using var stream = File.OpenRead(o.CacheFilePath);
            var snapshot = await JsonSerializer.DeserializeAsync<AniListPopularitySnapshot>(stream, JsonOptions, ct);

            if (snapshot == null || snapshot.Entries.Count == 0)
                return null;

            var age = timeProvider.GetUtcNow() - snapshot.FetchedAt;
            if (age > o.CacheMaxAge || age < TimeSpan.Zero)
            {
                logger.LogInformation("Ignoring AniList popularity cache from {FetchedAt}: too old.", snapshot.FetchedAt);
                return null;
            }

            return snapshot;
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            logger.LogWarning(ex, "Could not read the AniList popularity cache at {Path}.", o.CacheFilePath);
            return null;
        }
    }

    public async Task Save(AniListPopularitySnapshot snapshot, CancellationToken ct = default)
    {
        var o = options.CurrentValue;
        if (string.IsNullOrWhiteSpace(o.CacheFilePath))
            return;

        try
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(o.CacheFilePath));
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            var tempPath = o.CacheFilePath + ".tmp";
            await using (var stream = File.Create(tempPath))
            {
                await JsonSerializer.SerializeAsync(stream, snapshot, JsonOptions, ct);
            }

            File.Move(tempPath, o.CacheFilePath, overwrite: true);
        }
        catch (IOException ex)
        {
            logger.LogWarning(ex, "Could not write the AniList popularity cache to {Path}.", o.CacheFilePath);
        }
    }
}
