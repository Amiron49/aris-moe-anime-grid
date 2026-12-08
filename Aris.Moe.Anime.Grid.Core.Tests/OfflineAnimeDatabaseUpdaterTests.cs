using System.Text;
using Aris.Moe.Anime.Grid.DataAccess.OfflineAnimeDb;
using FluentResults;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Aris.Moe.Anime.Grid.Core.Tests;

public class OfflineAnimeDatabaseUpdaterTests : IDisposable
{
    private readonly IOfflineAnimeDatabaseDownloader _downloader;
    private readonly IOptionsMonitor<OfflineAnimeOptions> _options;
    private readonly ILogger<OfflineAnimeDatabaseUpdater> _logger;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IAnimeRepository _repository;
    private readonly string _directory;
    private readonly string _testFilePath;

    public OfflineAnimeDatabaseUpdaterTests()
    {
        _downloader = Substitute.For<IOfflineAnimeDatabaseDownloader>();
        _options = Substitute.For<IOptionsMonitor<OfflineAnimeOptions>>();
        _logger = Substitute.For<ILogger<OfflineAnimeDatabaseUpdater>>();
        _scopeFactory = Substitute.For<IServiceScopeFactory>();
        _repository = Substitute.For<IAnimeRepository>();
        _directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        _testFilePath = Path.Combine(_directory, "test-db.jsonl");

        _options.CurrentValue.Returns(new OfflineAnimeOptions { FilePath = _testFilePath, MinimumEntries = 2 });

        var scope = Substitute.For<IServiceScope>();
        var serviceProvider = Substitute.For<IServiceProvider>();

        _scopeFactory.CreateScope().Returns(scope);
        scope.ServiceProvider.Returns(serviceProvider);
        serviceProvider.GetService(typeof(IOfflineAnimeDatabaseDownloader)).Returns(_downloader);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    private OfflineAnimeDatabaseUpdater CreateUpdater() => new(_scopeFactory, _options, _repository, _logger);

    private const string ValidContent =
        """
        {"$schema":"x","lastUpdate":"2026-07-04"}
        {"sources":["https://myanimelist.net/anime/1"],"title":"A","type":"TV","episodes":1,"status":"FINISHED","animeSeason":{"season":"FALL","year":2020},"picture":"","thumbnail":"","synonyms":[],"studios":[],"producers":[],"relatedAnime":[],"tags":[]}
        {"sources":["https://myanimelist.net/anime/2"],"title":"B","type":"TV","episodes":1,"status":"FINISHED","animeSeason":{"season":"FALL","year":2020},"picture":"","thumbnail":"","synonyms":[],"studios":[],"producers":[],"relatedAnime":[],"tags":[]}
        """;

    private static Stream ToStream(string content) => new MemoryStream(Encoding.UTF8.GetBytes(content));

    private void SetupRelease(string tag, Func<string> content)
    {
        var releaseInfo = new RemoteReleaseInfo(tag, $"https://example.com/{tag}");
        _downloader.GetLatestReleaseInfo().Returns(Result.Ok(releaseInfo));
        _downloader.Download(releaseInfo.DownloadUrl).Returns(_ => Result.Ok(ToStream(content())));
    }

    [Test]
    public async Task Update_Downloads_IfNewReleaseFound_AndReloadsRepository()
    {
        SetupRelease("v1", () => ValidContent);

        var result = await CreateUpdater().Update();

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(await File.ReadAllTextAsync(_testFilePath)).IsEqualTo(ValidContent);
        await Assert.That(await File.ReadAllTextAsync(_testFilePath + ".tag")).IsEqualTo("v1");
        await Assert.That(File.Exists(_testFilePath + ".tmp")).IsFalse();
        await _repository.Received(1).Reload(Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Update_DoesNotDownload_IfSameTagAndFileExists()
    {
        SetupRelease("v1", () => ValidContent);
        await CreateUpdater().Update();
        _downloader.ClearReceivedCalls();

        var result = await CreateUpdater().Update();

        await Assert.That(result.IsSuccess).IsTrue();
        await _downloader.DidNotReceive().Download(Arg.Any<string>());
    }

    [Test]
    public async Task Update_PersistedTag_SurvivesRestart()
    {
        SetupRelease("v1", () => ValidContent);
        await CreateUpdater().Update();
        _downloader.ClearReceivedCalls();

        // A new updater instance simulates a restart.
        await CreateUpdater().Update();

        await _downloader.DidNotReceive().Download(Arg.Any<string>());
    }

    [Test]
    public async Task Update_ReDownloads_IfFileMissingEvenIfSameTag()
    {
        SetupRelease("v1", () => ValidContent);
        var updater = CreateUpdater();
        await updater.Update();
        File.Delete(_testFilePath);

        var result = await updater.Update();

        await Assert.That(result.IsSuccess).IsTrue();
        await _downloader.Received(2).Download("https://example.com/v1");
    }

    [Test]
    public async Task Update_BrokenDownload_KeepsOldFile_AndDoesNotReload()
    {
        SetupRelease("v1", () => ValidContent);
        await CreateUpdater().Update();
        _repository.ClearReceivedCalls();

        SetupRelease("v2", () => "garbage");
        var result = await CreateUpdater().Update();

        await Assert.That(result.IsFailed).IsTrue();
        await Assert.That(await File.ReadAllTextAsync(_testFilePath)).IsEqualTo(ValidContent);
        await Assert.That(await File.ReadAllTextAsync(_testFilePath + ".tag")).IsEqualTo("v1");
        await Assert.That(File.Exists(_testFilePath + ".tmp")).IsFalse();
        await _repository.DidNotReceive().Reload(Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Update_FailedDownload_KeepsOldFile()
    {
        SetupRelease("v1", () => ValidContent);
        await CreateUpdater().Update();

        var releaseInfo = new RemoteReleaseInfo("v2", "https://example.com/v2");
        _downloader.GetLatestReleaseInfo().Returns(Result.Ok(releaseInfo));
        _downloader.Download(releaseInfo.DownloadUrl).Returns(Result.Fail<Stream>("network down"));

        var result = await CreateUpdater().Update();

        await Assert.That(result.IsFailed).IsTrue();
        await Assert.That(await File.ReadAllTextAsync(_testFilePath)).IsEqualTo(ValidContent);
    }

    [Test]
    public async Task Validate_TooFewEntries_Fails()
    {
        Directory.CreateDirectory(_directory);
        var path = Path.Combine(_directory, "few.jsonl");
        await File.WriteAllTextAsync(path, ValidContent);

        var result = await OfflineAnimeDatabaseUpdater.Validate(path, 3);

        await Assert.That(result.IsFailed).IsTrue();
    }
}
