using System.Text;
using Aris.Moe.Anime.Grid.Core.Alerts;
using Aris.Moe.Anime.Grid.DataAccess.OfflineAnimeDb;
using FluentResults;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;

namespace Aris.Moe.Anime.Grid.Core.Tests;

/// <summary>
/// The update must never replace good data with bad: whatever fails (the download, parsing, a sanity check), the file on
/// disk and the anime in use stay as they were.
/// </summary>
public class OfflineAnimeDatabaseUpdaterTests : IDisposable
{
    private readonly IOfflineAnimeDatabaseDownloader _downloader;
    private readonly IOptionsMonitor<OfflineAnimeOptions> _options;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly string _directory;
    private readonly string _testFilePath;
    private readonly OfflineAnimeOptions _settings;
    private readonly OfflineAnimeRepository _repository;

    public OfflineAnimeDatabaseUpdaterTests()
    {
        _downloader = Substitute.For<IOfflineAnimeDatabaseDownloader>();
        _options = Substitute.For<IOptionsMonitor<OfflineAnimeOptions>>();
        _scopeFactory = Substitute.For<IServiceScopeFactory>();
        _directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        _testFilePath = Path.Combine(_directory, "test-db.jsonl");

        _settings = new OfflineAnimeOptions { FilePath = _testFilePath, MinimumEntries = 5 };
        _options.CurrentValue.Returns(_settings);
        _repository = NewRepository();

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

    private OfflineAnimeRepository NewRepository() => new(Options.Create(_settings));

    private OfflineAnimeDatabaseUpdater CreateUpdater(OfflineAnimeRepository? repository = null) =>
        new(_scopeFactory, _options, repository ?? _repository, Substitute.For<ILogger<OfflineAnimeDatabaseUpdater>>());

    private const string Metadata = """{"$schema":"x","lastUpdate":"2026-07-04"}""";

    private static string Entry(int id, string title = "A") =>
        $$"""{"sources":["https://myanimelist.net/anime/{{id}}"],"title":"{{title}}","type":"TV","episodes":1,"status":"FINISHED","animeSeason":{"season":"FALL","year":2020},"picture":"","thumbnail":"","synonyms":[],"studios":[],"producers":[],"relatedAnime":[],"tags":[]}""";

    private static string Content(int count, int firstId = 1) =>
        string.Join("\n", [Metadata, .. Enumerable.Range(firstId, count).Select(id => Entry(id, $"Anime {id}"))]) + "\n";

    private static readonly string V1 = Content(10);

    private static Stream ToStream(string content) => new MemoryStream(Encoding.UTF8.GetBytes(content));

    private void SetupRelease(string tag, Func<string> content) =>
        SetupRelease(tag, () => Result.Ok(ToStream(content())));

    private void SetupRelease(string tag, Func<Result<Stream>> download)
    {
        var releaseInfo = new RemoteReleaseInfo(tag, $"https://example.com/{tag}");
        _downloader.GetLatestReleaseInfo().Returns(Result.Ok(releaseInfo));
        _downloader.Download(releaseInfo.DownloadUrl).Returns(_ => download());
    }

    private async Task InstallV1()
    {
        SetupRelease("v1", () => V1);
        var result = await CreateUpdater().Update();
        await Assert.That(result.IsSuccess).IsTrue();
        _downloader.ClearReceivedCalls();
    }

    /// <summary>The update failed, and nothing changed: not the file, its tag, the data in use, nor leftovers.</summary>
    private async Task AssertV1Kept(Result result)
    {
        await Assert.That(result.IsFailed).IsTrue();
        await Assert.That(await File.ReadAllTextAsync(_testFilePath)).IsEqualTo(V1);
        await Assert.That(await File.ReadAllTextAsync(_testFilePath + ".tag")).IsEqualTo("v1");
        await Assert.That(File.Exists(_testFilePath + ".tmp")).IsFalse();
        await Assert.That((await _repository.GetAll()).Length).IsEqualTo(10);
        await Assert.That(await _repository.Get(1)).IsNotNull();
    }

    [Test]
    public async Task Update_Downloads_IfNewReleaseFound_AndSwapsInTheData()
    {
        await InstallV1();

        await Assert.That(await File.ReadAllTextAsync(_testFilePath)).IsEqualTo(V1);
        await Assert.That(await File.ReadAllTextAsync(_testFilePath + ".tag")).IsEqualTo("v1");
        await Assert.That(File.Exists(_testFilePath + ".tmp")).IsFalse();
        await Assert.That((await _repository.GetAll()).Length).IsEqualTo(10);
    }

    [Test]
    public async Task Update_NewRelease_ReplacesData_AndKeepsThePreviousFileAsBackup()
    {
        await InstallV1();
        var v2 = Content(11, firstId: 100);
        SetupRelease("v2", () => v2);

        var result = await CreateUpdater().Update();

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(await File.ReadAllTextAsync(_testFilePath)).IsEqualTo(v2);
        await Assert.That(await File.ReadAllTextAsync(_testFilePath + ".bak")).IsEqualTo(V1);
        await Assert.That(await File.ReadAllTextAsync(_testFilePath + ".tag")).IsEqualTo("v2");
        await Assert.That(await _repository.Get(100)).IsNotNull();
        await Assert.That(await _repository.Get(1)).IsNull();
    }

    [Test]
    public async Task Update_DoesNotDownload_IfSameTagAndFileExists()
    {
        await InstallV1();

        var result = await CreateUpdater().Update();

        await Assert.That(result.IsSuccess).IsTrue();
        await _downloader.DidNotReceive().Download(Arg.Any<string>());
    }

    [Test]
    public async Task Update_PersistedTag_SurvivesRestart()
    {
        await InstallV1();

        await CreateUpdater(NewRepository()).Update();

        await _downloader.DidNotReceive().Download(Arg.Any<string>());
    }

    [Test]
    public async Task Update_ReDownloads_IfFileMissingEvenIfSameTag()
    {
        await InstallV1();
        File.Delete(_testFilePath);

        var result = await CreateUpdater().Update();

        await Assert.That(result.IsSuccess).IsTrue();
        await _downloader.Received(1).Download("https://example.com/v1");
    }

    [Test]
    public async Task Update_OldLatestRelease_RaisesStaleAlert_AndStillInstalls()
    {
        var now = new DateTimeOffset(2026, 12, 9, 0, 0, 0, TimeSpan.Zero);
        var alerts = Substitute.For<IAlerts>();
        var info = new RemoteReleaseInfo("2026-27", "https://example.com/2026-27", now.AddDays(-30));
        _downloader.GetLatestReleaseInfo().Returns(Result.Ok(info));
        _downloader.Download(info.DownloadUrl).Returns(_ => Result.Ok(ToStream(V1)));
        var updater = new OfflineAnimeDatabaseUpdater(_scopeFactory, _options, _repository,
            Substitute.For<ILogger<OfflineAnimeDatabaseUpdater>>(), alerts, new FakeTimeProvider(now));

        var result = await updater.Update();

        await Assert.That(result.IsSuccess).IsTrue();
        alerts.Received(1).Raise(AlertKind.AnimeDatabaseStale, Arg.Is<string>(m => m.Contains("2026-27") && m.Contains("30 days")));
    }

    [Test]
    public async Task Update_RecentLatestRelease_RaisesNoAlert()
    {
        var now = new DateTimeOffset(2026, 12, 9, 0, 0, 0, TimeSpan.Zero);
        var alerts = Substitute.For<IAlerts>();
        var info = new RemoteReleaseInfo("2026-49", "https://example.com/2026-49", now.AddDays(-3));
        _downloader.GetLatestReleaseInfo().Returns(Result.Ok(info));
        _downloader.Download(info.DownloadUrl).Returns(_ => Result.Ok(ToStream(V1)));
        var updater = new OfflineAnimeDatabaseUpdater(_scopeFactory, _options, _repository,
            Substitute.For<ILogger<OfflineAnimeDatabaseUpdater>>(), alerts, new FakeTimeProvider(now));

        await updater.Update();

        alerts.DidNotReceiveWithAnyArgs().Raise(default, default!);
    }

    [Test]
    public async Task Update_ReleaseInfoUnavailable_KeepsData()
    {
        await InstallV1();
        _downloader.GetLatestReleaseInfo().Returns(Result.Fail<RemoteReleaseInfo>("GitHub is down"));

        await AssertV1Kept(await CreateUpdater().Update());
    }

    [Test]
    public async Task Update_FailedDownload_KeepsData()
    {
        await InstallV1();
        SetupRelease("v2", () => Result.Fail<Stream>("network down"));

        await AssertV1Kept(await CreateUpdater().Update());
    }

    [Test]
    public async Task Update_DownloadBreaksOffMidway_KeepsData()
    {
        await InstallV1();
        SetupRelease("v2", () => Result.Ok<Stream>(new BreakingStream(Encoding.UTF8.GetBytes(Content(20)), breakAfter: 300)));

        await AssertV1Kept(await CreateUpdater().Update());
    }

    [Test]
    public async Task Update_TruncatedFile_KeepsData()
    {
        await InstallV1();
        var full = Content(20);
        SetupRelease("v2", () => full[..^20]); // Ends partway through the last entry.

        await AssertV1Kept(await CreateUpdater().Update());
    }

    [Test]
    public async Task Update_EmptyFile_KeepsData()
    {
        await InstallV1();
        SetupRelease("v2", () => "");

        await AssertV1Kept(await CreateUpdater().Update());
    }

    [Test]
    public async Task Update_Garbage_KeepsData()
    {
        await InstallV1();
        SetupRelease("v2", () => "<html>rate limited</html>");

        await AssertV1Kept(await CreateUpdater().Update());
    }

    [Test]
    public async Task Update_NoMetadataLine_KeepsData()
    {
        await InstallV1();
        SetupRelease("v2", () => string.Join("\n", Enumerable.Range(1, 20).Select(id => Entry(id))));

        await AssertV1Kept(await CreateUpdater().Update());
    }

    [Test]
    public async Task Update_OneMalformedLine_KeepsData()
    {
        await InstallV1();
        SetupRelease("v2", () => Content(20) + "{\"sources\":[\"https://myanimelist.net/anime/999\"],\"title\":\n");

        await AssertV1Kept(await CreateUpdater().Update());
    }

    [Test]
    public async Task Update_EntryMissingRequiredField_KeepsData()
    {
        await InstallV1();
        var noTitle = Entry(999).Replace("\"title\":\"A\",", "");
        SetupRelease("v2", () => Content(20) + noTitle + "\n");

        await AssertV1Kept(await CreateUpdater().Update());
    }

    [Test]
    public async Task Update_CountDropsBelowNinetyPercent_KeepsData()
    {
        await InstallV1();
        SetupRelease("v2", () => Content(8)); // 80% of the 10 in use, and still above the floor of 5.

        await AssertV1Kept(await CreateUpdater().Update());
    }

    [Test]
    public async Task Update_CountDropsSlightly_IsAccepted()
    {
        await InstallV1();
        SetupRelease("v2", () => Content(9)); // 90% of the 10 in use.

        var result = await CreateUpdater().Update();

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That((await _repository.GetAll()).Length).IsEqualTo(9);
    }

    [Test]
    public async Task Update_FirstDownloadBelowFloor_IsRejected()
    {
        SetupRelease("v1", () => Content(4));

        var result = await CreateUpdater().Update();

        await Assert.That(result.IsFailed).IsTrue();
        await Assert.That(File.Exists(_testFilePath)).IsFalse();
        await Assert.That(File.Exists(_testFilePath + ".tag")).IsFalse();
        await Assert.That(File.Exists(_testFilePath + ".tmp")).IsFalse();
        await Assert.That(_repository.IsLoaded).IsFalse();
    }

    [Test]
    public async Task Update_AfterAFailure_TriesAgainNextTime()
    {
        await InstallV1();
        SetupRelease("v2", () => "garbage");
        await CreateUpdater().Update();

        var v2 = Content(12);
        SetupRelease("v2", () => v2);
        var result = await CreateUpdater().Update();

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That((await _repository.GetAll()).Length).IsEqualTo(12);
    }

    [Test]
    public async Task Startup_CorruptFile_FallsBackToLastGoodCopy_AndDownloadsAgain()
    {
        await InstallV1();
        var v2 = Content(11, firstId: 100);
        SetupRelease("v2", () => v2);
        await CreateUpdater().Update();

        // The live file got cut short (a crash, a full disk); then the app restarts.
        await File.WriteAllTextAsync(_testFilePath, v2[..(v2.Length / 2)]);
        var restarted = NewRepository();

        var all = await restarted.GetAll();

        await Assert.That(all.Length).IsEqualTo(10);
        await Assert.That(await restarted.Get(1)).IsNotNull();
        await Assert.That(await File.ReadAllTextAsync(_testFilePath)).IsEqualTo(V1);
        // Without its tag, the next check downloads the current release again instead of trusting the restored file.
        await Assert.That(File.Exists(_testFilePath + ".tag")).IsFalse();

        _downloader.ClearReceivedCalls();
        var result = await CreateUpdater(restarted).Update();
        await Assert.That(result.IsSuccess).IsTrue();
        await _downloader.Received(1).Download("https://example.com/v2");
        await Assert.That(await restarted.Get(100)).IsNotNull();
    }

    [Test]
    public async Task Startup_CorruptFile_WithoutBackup_StillServesWhatCanBeRead()
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(_testFilePath, Content(10) + "{broken\n");

        var all = await NewRepository().GetAll();

        await Assert.That(all.Length).IsEqualTo(10);
    }

    [Test]
    public async Task Reload_BadFile_KeepsData()
    {
        await InstallV1();
        await File.WriteAllTextAsync(_testFilePath, "garbage");

        await _repository.Reload();

        await Assert.That((await _repository.GetAll()).Length).IsEqualTo(10);
    }

    /// <summary>A response body that fails partway, as when the connection drops.</summary>
    private sealed class BreakingStream(byte[] data, int breakAfter) : Stream
    {
        private int _position;

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (_position >= breakAfter)
                throw new IOException("Connection reset.");
            var read = Math.Min(count, breakAfter - _position);
            Array.Copy(data, _position, buffer, offset, read);
            _position += read;
            return read;
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => data.Length;
        public override long Position { get => _position; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
