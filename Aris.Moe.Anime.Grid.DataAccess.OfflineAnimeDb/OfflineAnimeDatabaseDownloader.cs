using System.Text.Json;
using System.Text.Json.Serialization;
using FluentResults;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.DataAccess.OfflineAnimeDb;

public class OfflineAnimeDatabaseDownloader : IOfflineAnimeDatabaseDownloader
{
    private readonly HttpClient _httpClient;
    private readonly string _latestReleaseUrl;
    // The uncompressed file. The .zst one is ten times smaller, but it is compressed with a 128 MB window, which the
    // decompressor has to hold in memory: too much for a small server, and only a few seconds of download saved.
    private const string AssetName = "anime-offline-database.jsonl";

    public OfflineAnimeDatabaseDownloader(HttpClient httpClient, IOptions<OfflineAnimeOptions>? options = null)
    {
        _httpClient = httpClient;
        var repository = (options?.Value ?? new OfflineAnimeOptions()).Repository.Trim('/');
        _latestReleaseUrl = $"https://api.github.com/repos/{repository}/releases/latest";
        if (_httpClient.DefaultRequestHeaders.UserAgent.Count == 0)
        {
            _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("Aris.Moe.Anime.Grid");
        }
    }

    public async Task<Result<Stream>> DownloadLatest()
    {
        var infoResult = await GetLatestReleaseInfo();
        if (infoResult.IsFailed)
            return infoResult.ToResult<Stream>();

        return await Download(infoResult.Value.DownloadUrl);
    }

    public async Task<Result<RemoteReleaseInfo>> GetLatestReleaseInfo()
    {
        try
        {
            var releaseResponse = await _httpClient.GetAsync(_latestReleaseUrl);

            if (releaseResponse.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                return Result.Fail("No release could be found.");
            }

            if (!releaseResponse.IsSuccessStatusCode)
            {
                return Result.Fail($"Failed to fetch latest release from GitHub. Status code: {releaseResponse.StatusCode}");
            }

            var releaseJson = await releaseResponse.Content.ReadAsStringAsync();
            var release = JsonSerializer.Deserialize<GithubRelease>(releaseJson);

            if (release == null)
            {
                return Result.Fail("Failed to deserialize GitHub release response.");
            }

            var asset = release.Assets.FirstOrDefault(a => a.Name == AssetName);
            if (asset == null)
            {
                return Result.Fail($"The file '{AssetName}' could not be found in the latest release.");
            }

            return Result.Ok(new RemoteReleaseInfo(release.TagName, asset.BrowserDownloadUrl, release.PublishedAt));
        }
        catch (Exception ex)
        {
            return Result.Fail(new Error("An error occurred while fetching the latest release info.").CausedBy(ex));
        }
    }

    public async Task<Result<Stream>> Download(string downloadUrl)
    {
        try
        {
            var downloadResponse = await _httpClient.GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead);
            if (!downloadResponse.IsSuccessStatusCode)
            {
                return Result.Fail($"An error occurred while downloading the file. Status code: {downloadResponse.StatusCode}");
            }

            var stream = await downloadResponse.Content.ReadAsStreamAsync();
            return Result.Ok(downloadResponse.Content.Headers.ContentLength is { } length
                ? new LengthCheckingStream(stream, length)
                : stream);
        }
        catch (Exception ex)
        {
            return Result.Fail(new Error("An error occurred while downloading the release.").CausedBy(ex));
        }
    }
}

internal class GithubRelease
{
    [JsonPropertyName("tag_name")]
    public string TagName { get; set; } = string.Empty;

    [JsonPropertyName("published_at")]
    public DateTimeOffset? PublishedAt { get; set; }

    [JsonPropertyName("assets")]
    public List<GithubAsset> Assets { get; set; } = new();
}

internal class GithubAsset
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("browser_download_url")]
    public string BrowserDownloadUrl { get; set; } = string.Empty;
}

/// <summary>
/// Throws when the stream ends before or after the length the server announced, so a download cut short is never
/// taken for a whole file.
/// </summary>
internal sealed class LengthCheckingStream(Stream inner, long expectedLength) : Stream
{
    private long _read;

    public override int Read(byte[] buffer, int offset, int count) => Count(inner.Read(buffer, offset, count));

    public override int Read(Span<byte> buffer) => Count(inner.Read(buffer));

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
        Count(await inner.ReadAsync(buffer, cancellationToken));

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    private int Count(int read)
    {
        _read += read;
        if (read == 0 && _read != expectedLength || _read > expectedLength)
            throw new IOException($"The download has {_read} bytes, the server announced {expectedLength}.");
        return read;
    }

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => expectedLength;
    public override long Position { get => _read; set => throw new NotSupportedException(); }
    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            inner.Dispose();
        base.Dispose(disposing);
    }
}
