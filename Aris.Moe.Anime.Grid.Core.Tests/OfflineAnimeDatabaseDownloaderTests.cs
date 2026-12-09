using System.Net;
using System.Text;
using System.Text.Json;
using Aris.Moe.Anime.Grid.DataAccess.OfflineAnimeDb;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.Core.Tests;

public class OfflineAnimeDatabaseDownloaderTests
{
    [Test]
    public async Task DownloadLatest_Successful()
    {
        var releaseJson = JsonSerializer.Serialize(new
        {
            assets = new[]
            {
                new { name = "other.txt", browser_download_url = "https://example.com/other.txt" },
                new { name = "anime-offline-database.jsonl", browser_download_url = "https://example.com/download" }
            }
        });

        var handler = new TestHttpMessageHandler(request =>
        {
            if (request.RequestUri!.ToString().EndsWith("/releases/latest"))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(releaseJson, Encoding.UTF8, "application/json")
                });
            }

            if (request.RequestUri!.ToString() == "https://example.com/download")
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(Encoding.UTF8.GetBytes("test content"))
                });
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        });

        var httpClient = new HttpClient(handler);
        var downloader = new OfflineAnimeDatabaseDownloader(httpClient);

        var result = await downloader.DownloadLatest();

        await Assert.That(result.IsSuccess).IsTrue();
        using var stream = result.Value;
        using var reader = new StreamReader(stream);
        var content = await reader.ReadToEndAsync();
        await Assert.That(content).IsEqualTo("test content");
    }

    [Test]
    public async Task GetLatestReleaseInfo_AsksTheConfiguredRepository_AndReadsThePublishDate()
    {
        var releaseJson = JsonSerializer.Serialize(new
        {
            tag_name = "2026-49",
            published_at = "2026-12-06T10:00:00Z",
            assets = new[]
            {
                new { name = "anime-offline-database.jsonl", browser_download_url = "https://example.com/download" }
            }
        });
        var requested = new List<string>();
        var handler = new TestHttpMessageHandler(request =>
        {
            requested.Add(request.RequestUri!.ToString());
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(releaseJson, Encoding.UTF8, "application/json")
            });
        });
        var options = Options.Create(new OfflineAnimeOptions { Repository = "someone/some-fork" });

        var result = await new OfflineAnimeDatabaseDownloader(new HttpClient(handler), options).GetLatestReleaseInfo();

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(requested.Single()).IsEqualTo("https://api.github.com/repos/someone/some-fork/releases/latest");
        await Assert.That(result.Value.PublishedAt).IsEqualTo(new DateTimeOffset(2026, 12, 6, 10, 0, 0, TimeSpan.Zero));
    }

    [Test]
    public async Task GetLatestReleaseInfo_DefaultsToTheMaintainedSuccessor()
    {
        var requested = new List<string>();
        var handler = new TestHttpMessageHandler(request =>
        {
            requested.Add(request.RequestUri!.ToString());
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        });

        await new OfflineAnimeDatabaseDownloader(new HttpClient(handler)).GetLatestReleaseInfo();

        await Assert.That(requested.Single()).IsEqualTo("https://api.github.com/repos/cedya77/anime-offline-database/releases/latest");
    }

    [Test]
    public async Task GetLatestReleaseInfo_Successful()
    {
        var releaseJson = JsonSerializer.Serialize(new
        {
            tag_name = "v1.2.3",
            assets = new[]
            {
                new { name = "anime-offline-database.jsonl", browser_download_url = "https://example.com/download" }
            }
        });

        var handler = new TestHttpMessageHandler(request =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(releaseJson, Encoding.UTF8, "application/json")
            }));

        var httpClient = new HttpClient(handler);
        var downloader = new OfflineAnimeDatabaseDownloader(httpClient);

        var result = await downloader.GetLatestReleaseInfo();

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(result.Value.TagName).IsEqualTo("v1.2.3");
        await Assert.That(result.Value.DownloadUrl).IsEqualTo("https://example.com/download");
    }

    [Test]
    public async Task Download_Successful()
    {
        var handler = new TestHttpMessageHandler(request =>
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(Encoding.UTF8.GetBytes("test content"))
            });
        });

        var httpClient = new HttpClient(handler);
        var downloader = new OfflineAnimeDatabaseDownloader(httpClient);

        var result = await downloader.Download("https://example.com/download");

        await Assert.That(result.IsSuccess).IsTrue();
        using var stream = result.Value;
        using var reader = new StreamReader(stream);
        var content = await reader.ReadToEndAsync();
        await Assert.That(content).IsEqualTo("test content");
    }

    [Test]
    public async Task Download_ShorterThanAnnounced_Throws()
    {
        var handler = new TestHttpMessageHandler(_ =>
        {
            var content = new ByteArrayContent(Encoding.UTF8.GetBytes("test content"));
            content.Headers.ContentLength = 100;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        });

        var result = await new OfflineAnimeDatabaseDownloader(new HttpClient(handler)).Download("https://example.com/download");

        await Assert.That(result.IsSuccess).IsTrue();
        await using var stream = result.Value;
        await Assert.That(async () => await stream.CopyToAsync(Stream.Null)).Throws<IOException>();
    }

    [Test]
    public async Task DownloadLatest_NoReleaseFound()
    {
        var handler = new TestHttpMessageHandler(request => 
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)));

        var httpClient = new HttpClient(handler);
        var downloader = new OfflineAnimeDatabaseDownloader(httpClient);

        var result = await downloader.DownloadLatest();

        await Assert.That(result.IsFailed).IsTrue();
        await Assert.That(result.Errors[0].Message).IsEqualTo("No release could be found.");
    }

    [Test]
    public async Task DownloadLatest_AssetNotFound()
    {
        var releaseJson = JsonSerializer.Serialize(new
        {
            assets = new[]
            {
                new { name = "other.txt", browser_download_url = "https://example.com/other.txt" }
            }
        });

        var handler = new TestHttpMessageHandler(request =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(releaseJson, Encoding.UTF8, "application/json")
            }));

        var httpClient = new HttpClient(handler);
        var downloader = new OfflineAnimeDatabaseDownloader(httpClient);

        var result = await downloader.DownloadLatest();

        await Assert.That(result.IsFailed).IsTrue();
        await Assert.That(result.Errors[0].Message).IsEqualTo("The file 'anime-offline-database.jsonl' could not be found in the latest release.");
    }

    [Test]
    public async Task DownloadLatest_DownloadError()
    {
        var releaseJson = JsonSerializer.Serialize(new
        {
            assets = new[]
            {
                new { name = "anime-offline-database.jsonl", browser_download_url = "https://example.com/download" }
            }
        });

        var handler = new TestHttpMessageHandler(request =>
        {
            if (request.RequestUri!.ToString().EndsWith("/releases/latest"))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(releaseJson, Encoding.UTF8, "application/json")
                });
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError));
        });

        var httpClient = new HttpClient(handler);
        var downloader = new OfflineAnimeDatabaseDownloader(httpClient);

        var result = await downloader.DownloadLatest();

        await Assert.That(result.IsFailed).IsTrue();
        await Assert.That(result.Errors[0].Message).IsEqualTo("An error occurred while downloading the file. Status code: InternalServerError");
    }
}

public class TestHttpMessageHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> handler) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        return handler(request);
    }
}
