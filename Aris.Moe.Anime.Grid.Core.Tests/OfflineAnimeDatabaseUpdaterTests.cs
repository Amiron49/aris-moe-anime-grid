using Aris.Moe.Anime.Grid.DataAccess.OfflineAnimeDb;
using FluentResults;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Aris.Moe.Anime.Grid.Core.Tests;

public class OfflineAnimeDatabaseUpdaterTests
{
    private IOfflineAnimeDatabaseDownloader _downloader = null!;
    private IOptionsMonitor<OfflineAnimeOptions> _options = null!;
    private ILogger<OfflineAnimeDatabaseUpdater> _logger = null!;
    private IServiceScopeFactory _scopeFactory = null!;
    private string _testFilePath = null!;

    public OfflineAnimeDatabaseUpdaterTests()
    {
        _downloader = Substitute.For<IOfflineAnimeDatabaseDownloader>();
        _options = Substitute.For<IOptionsMonitor<OfflineAnimeOptions>>();
        _logger = Substitute.For<ILogger<OfflineAnimeDatabaseUpdater>>();
        _scopeFactory = Substitute.For<IServiceScopeFactory>();
        _testFilePath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString(), "test-db.jsonl");

        var options = new OfflineAnimeOptions { FilePath = _testFilePath };
        _options.CurrentValue.Returns(options);

        var scope = Substitute.For<IServiceScope>();
        var serviceProvider = Substitute.For<IServiceProvider>();
        
        _scopeFactory.CreateScope().Returns(scope);
        scope.ServiceProvider.Returns(serviceProvider);
        serviceProvider.GetService(typeof(IOfflineAnimeDatabaseDownloader)).Returns(_downloader);
    }

    [Test]
    public async Task Update_Downloads_IfNewReleaseFound()
    {
        var releaseInfo = new RemoteReleaseInfo("v1", "https://example.com/v1");
        _downloader.GetLatestReleaseInfo().Returns(Result.Ok(releaseInfo));
        
        var stream = new MemoryStream("test content"u8.ToArray());
        _downloader.Download(releaseInfo.DownloadUrl).Returns(Result.Ok<Stream>(stream));

        var updater = new OfflineAnimeDatabaseUpdater(_scopeFactory, _options, _logger);
        
        var result = await updater.Update();

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(File.Exists(_testFilePath)).IsTrue();
        await Assert.That(await File.ReadAllTextAsync(_testFilePath)).IsEqualTo("test content");
        
        // Cleanup
        Cleanup();
    }

    [Test]
    public async Task Update_DoesNotDownload_IfSameTagAndFileExists()
    {
        var releaseInfo = new RemoteReleaseInfo("v1", "https://example.com/v1");
        _downloader.GetLatestReleaseInfo().Returns(Result.Ok(releaseInfo));
        
        var stream = new MemoryStream("test content"u8.ToArray());
        _downloader.Download(releaseInfo.DownloadUrl).Returns(Result.Ok<Stream>(stream));

        var updater = new OfflineAnimeDatabaseUpdater(_scopeFactory, _options, _logger);
        
        // First update
        await updater.Update();
        
        // Clear received calls to download
        _downloader.ClearReceivedCalls();
        
        // Second update
        var result = await updater.Update();

        await Assert.That(result.IsSuccess).IsTrue();
        await _downloader.DidNotReceive().Download(Arg.Any<string>());
        
        Cleanup();
    }

    [Test]
    public async Task Update_ReDownloads_IfFileMissingEvenIfSameTag()
    {
        var releaseInfo = new RemoteReleaseInfo("v1", "https://example.com/v1");
        _downloader.GetLatestReleaseInfo().Returns(Result.Ok(releaseInfo));
        
        _downloader.Download(releaseInfo.DownloadUrl).Returns(_ => Result.Ok<Stream>(new MemoryStream("test content"u8.ToArray())));

        var updater = new OfflineAnimeDatabaseUpdater(_scopeFactory, _options, _logger);
        
        // First update
        await updater.Update();
        
        // Delete file
        File.Delete(_testFilePath);
        
        // Second update
        var result = await updater.Update();

        await Assert.That(result.IsSuccess).IsTrue();
        await _downloader.Received(2).Download(releaseInfo.DownloadUrl);
        
        Cleanup();
    }

    private void Cleanup()
    {
        if (File.Exists(_testFilePath))
        {
            File.Delete(_testFilePath);
            var dir = Path.GetDirectoryName(_testFilePath);
            if (Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any())
                Directory.Delete(dir);
        }
    }
}
