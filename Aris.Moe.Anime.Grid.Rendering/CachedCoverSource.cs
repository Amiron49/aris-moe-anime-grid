using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.Rendering;

public class RenderingOptions
{
    public const string SectionName = "Rendering";

    /// <summary>
    /// Where downloaded covers are kept.
    /// </summary>
    public string CoverCacheDirectory { get; set; } = "data/covers";

    public TimeSpan CoverCacheMaxAge { get; set; } = TimeSpan.FromDays(30);

    public TimeSpan DownloadTimeout { get; set; } = TimeSpan.FromSeconds(10);
}

/// <summary>
/// Downloads covers and keeps them on disk for <see cref="RenderingOptions.CoverCacheMaxAge"/>. When a download fails
/// an old cached copy is used if there is one; otherwise the cell is drawn without a cover.
/// </summary>
public class CachedCoverSource(
    IHttpClientFactory httpClientFactory,
    IOptions<RenderingOptions> options,
    TimeProvider timeProvider,
    ILogger<CachedCoverSource> logger) : ICoverSource
{
    public const string HttpClientName = "covers";

    public async Task<byte[]?> Get(string url, CancellationToken ct)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
            return null;

        var directory = options.Value.CoverCacheDirectory;
        var path = Path.Combine(directory, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url))) + ".img");
        var cached = File.Exists(path);
        if (cached && timeProvider.GetUtcNow() - File.GetLastWriteTimeUtc(path) < options.Value.CoverCacheMaxAge)
            return await File.ReadAllBytesAsync(path, ct);

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(options.Value.DownloadTimeout);
            var client = httpClientFactory.CreateClient(HttpClientName);
            var bytes = await client.GetByteArrayAsync(uri, timeout.Token);

            Directory.CreateDirectory(directory);
            await File.WriteAllBytesAsync(path, bytes, ct);
            return bytes;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException && !ct.IsCancellationRequested)
        {
            logger.LogInformation("Cover {Url} could not be downloaded: {Error}", url, ex.Message);
            return cached ? await File.ReadAllBytesAsync(path, ct) : null;
        }
    }
}

public static class RenderingServiceCollectionExtensions
{
    public static IServiceCollection AddGridImageRenderer(this IServiceCollection services)
    {
        services.AddOptions<RenderingOptions>().BindConfiguration(RenderingOptions.SectionName);
        services.AddHttpClient(CachedCoverSource.HttpClientName, c =>
            c.DefaultRequestHeaders.UserAgent.ParseAdd("AnimeGrid/1.0 (+https://anime-grid.aris.moe)"));
        services.AddSingleton<ICoverSource, CachedCoverSource>();
        services.AddSingleton<IGridImageRenderer, SkiaGridImageRenderer>();
        return services;
    }
}
