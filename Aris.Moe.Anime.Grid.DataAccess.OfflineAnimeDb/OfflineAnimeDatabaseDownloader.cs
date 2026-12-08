using System.Text.Json;
using System.Text.Json.Serialization;
using FluentResults;

namespace Aris.Moe.Anime.Grid.DataAccess.OfflineAnimeDb;

public class OfflineAnimeDatabaseDownloader : IOfflineAnimeDatabaseDownloader
{
    private readonly HttpClient _httpClient;
    private const string LatestReleaseUrl = "https://api.github.com/repos/manami-project/anime-offline-database/releases/latest";
    // The uncompressed file. The .zst one is ten times smaller, but it is compressed with a 128 MB window, which the
    // decompressor has to hold in memory: too much for a small server, and only a few seconds of download saved.
    private const string AssetName = "anime-offline-database.jsonl";

    public OfflineAnimeDatabaseDownloader(HttpClient httpClient)
    {
        _httpClient = httpClient;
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
            var releaseResponse = await _httpClient.GetAsync(LatestReleaseUrl);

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

            return Result.Ok(new RemoteReleaseInfo(release.TagName, asset.BrowserDownloadUrl));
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

            return Result.Ok(await downloadResponse.Content.ReadAsStreamAsync());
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
