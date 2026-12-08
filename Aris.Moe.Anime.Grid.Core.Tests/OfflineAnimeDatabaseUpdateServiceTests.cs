using Aris.Moe.Anime.Grid.DataAccess.OfflineAnimeDb;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Aris.Moe.Anime.Grid.Core.Tests;

public class OfflineAnimeDatabaseUpdateServiceTests
{
    [Test]
    public async Task Service_CallsUpdaterOnStartup()
    {
        var updater = Substitute.For<IOfflineAnimeDatabaseUpdater>();
        var logger = Substitute.For<ILogger<OfflineAnimeDatabaseUpdateService>>();
        var options = Substitute.For<IOptionsMonitor<OfflineAnimeOptions>>();
        options.CurrentValue.Returns(new OfflineAnimeOptions());
        var service = new OfflineAnimeDatabaseUpdateService(updater, options, logger);
        
        using var cts = new CancellationTokenSource();
        var task = service.StartAsync(cts.Token);
        
        await Task.Delay(100);
        await cts.CancelAsync();
        await task;

        await updater.Received().Update(Arg.Any<CancellationToken>());
    }
}
