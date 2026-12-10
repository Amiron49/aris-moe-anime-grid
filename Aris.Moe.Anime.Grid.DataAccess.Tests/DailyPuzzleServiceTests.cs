using Aris.Moe.Anime.Grid.Core;
using Aris.Moe.Anime.Grid.Core.Anime;
using Aris.Moe.Anime.Grid.Core.Daily;
using Aris.Moe.Anime.Grid.Core.Grid;
using Aris.Moe.Anime.Grid.Core.Search;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Aris.Moe.Anime.Grid.DataAccess.Tests;

/// <summary>
/// <see cref="DailyPuzzleService"/> against a real (SQLite) grid repository.
/// </summary>
public class DailyPuzzleServiceTests
{
    private static readonly DateOnly Today = new(2026, 12, 8);

    private static AnimeInfo[] Pool()
    {
        string[] tags = ["action", "comedy", "drama", "fantasy", "romance", "school", "magic", "isekai", "mecha", "sports"];
        return Enumerable.Range(1, 600).Select(i => new AnimeInfo
        {
            Id = i, Title = $"Anime {i}", Synonyms = [], Year = 1990 + i % 30, ImageUrl = "",
            Format = i % 3 == 0 ? Format.Movie : Format.TV, Score = 5 + i % 5, Top = i, SourceCount = 3,
            Tags = [tags[i % 10], tags[(i + 3) % 10], tags[(i + 6) % 10], i % 2 == 0 ? "based on a manga" : "original work"],
            Studios = [i % 4 == 0 ? "studio a" : "studio b"], Relations = []
        }).ToArray();
    }

    private sealed class Setup : IDisposable
    {
        public TestDatabase Db { get; } = new();
        public DailyPuzzleOptions Options { get; } = new()
        {
            GridSize = 3, ScheduleDaysAhead = 3, MinMatchesPerCell = 5, MaxMatchesPerCell = 600, RestrictionCooldownDays = 2
        };
        public RestrictionOptions Restrictions { get; } = new() { MinWellKnownMatches = 0 };
        public IPuzzleClock Clock { get; } = Substitute.For<IPuzzleClock>();
        public AnimeInfo[] Anime { get; set; } = Pool();

        public Setup()
        {
            Clock.Today.Returns(Today);
            Db.Anime.GetAll().Returns(_ => Anime);
            Db.Anime.IsLoaded.Returns(_ => Anime.Length > 0);
        }

        public DailyPuzzleService Create(IServiceScope scope) => new(
            scope.ServiceProvider.GetRequiredService<IGridRepository>(),
            Db.Anime,
            new InMemoryAnimeSearch(Db.Anime),
            Clock,
            Monitor(Options),
            Monitor(Restrictions),
            NullLogger<DailyPuzzleService>.Instance);

        private static IOptionsMonitor<T> Monitor<T>(T value)
        {
            var monitor = Substitute.For<IOptionsMonitor<T>>();
            monitor.CurrentValue.Returns(value);
            return monitor;
        }

        public void Dispose() => Db.Dispose();
    }

    [Test]
    public async Task EnsureScheduled_FillsTodayAndDaysAhead()
    {
        using var setup = new Setup();
        using var scope = setup.Db.Scope();
        var service = setup.Create(scope);

        var result = await service.EnsureScheduled();

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(result.Value).IsEqualTo(4);
        var schedule = await scope.ServiceProvider.GetRequiredService<IGridRepository>().GetSchedule(Today, Today.AddDays(10));
        await Assert.That(schedule.Select(s => s.Date)).IsEquivalentTo(Enumerable.Range(0, 4).Select(i => Today.AddDays(i)));
    }

    [Test]
    public async Task EnsureScheduled_NeverOverwrites()
    {
        using var setup = new Setup();
        using var scope = setup.Db.Scope();
        var service = setup.Create(scope);
        await service.EnsureScheduled();
        var before = (await scope.ServiceProvider.GetRequiredService<IGridRepository>().GetByDate(Today))!.Id;

        var again = await service.EnsureScheduled();

        await Assert.That(again.Value).IsEqualTo(0);
        await Assert.That((await scope.ServiceProvider.GetRequiredService<IGridRepository>().GetByDate(Today))!.Id).IsEqualTo(before);
    }

    [Test]
    public async Task EnsureScheduled_FailsWithoutData_ThenRecovers()
    {
        using var setup = new Setup();
        setup.Anime = [];
        using var scope = setup.Db.Scope();
        var service = setup.Create(scope);

        var failed = await service.EnsureScheduled();
        await Assert.That(failed.IsFailed).IsTrue();

        setup.Anime = Pool();
        var recovered = await service.EnsureScheduled();
        await Assert.That(recovered.Value).IsEqualTo(4);
    }

    [Test]
    public async Task Generation_RespectsCooldown()
    {
        using var setup = new Setup();
        using var scope = setup.Db.Scope();
        var service = setup.Create(scope);
        await service.EnsureScheduled();

        var repository = scope.ServiceProvider.GetRequiredService<IGridRepository>();
        for (var i = 0; i < 4; i++)
        {
            var day = Today.AddDays(i);
            var own = (await repository.GetByDate(day))!.Restrictions.Select(r => r.Identity).ToHashSet();
            var nearby = await repository.GetRestrictionsUsedBetween(day.AddDays(-2), day.AddDays(2), except: day);

            // Grids are generated in date order, so each grid avoids the ones before it.
            var earlier = (await repository.GetRestrictionsUsedBetween(day.AddDays(-2), day.AddDays(-1))).Select(r => r.Identity);
            await Assert.That(own.Intersect(earlier)).IsEmpty();
            await Assert.That(nearby).IsNotNull();
        }
    }

    [Test]
    public async Task GetForDate_GeneratesTodayOnDemand_ButNotOtherDays()
    {
        using var setup = new Setup();
        using var scope = setup.Db.Scope();
        var service = setup.Create(scope);

        await Assert.That(await service.GetForDate(Today.AddDays(-1))).IsNull();
        await Assert.That(await service.GetForDate(Today)).IsNotNull();
    }

    [Test]
    public async Task ReplaceForDate_PlayedGrid_Fails()
    {
        using var setup = new Setup();
        using var scope = setup.Db.Scope();
        var service = setup.Create(scope);
        var grid = (await service.GenerateForDate(Today)).Value;

        var replaced = await service.ReplaceForDate(Today);
        await Assert.That(replaced.IsSuccess).IsTrue();
        await Assert.That(replaced.Value.Grid.Id).IsNotEqualTo(grid.Id);
        await Assert.That(replaced.Value.VoidedPlays).IsEqualTo(0);

        await scope.ServiceProvider.GetRequiredService<IAnimeGridRepository>()
            .Insert(Guid.NewGuid(), new AnimeGrid(Guid.NewGuid(), replaced.Value.Grid, []));

        var blocked = await service.ReplaceForDate(Today);
        await Assert.That(blocked.HasError<GridAlreadyPlayedError>()).IsTrue();
        await Assert.That(blocked.Errors.OfType<GridAlreadyPlayedError>().Single().Plays).IsEqualTo(1);
    }

    [Test]
    public async Task ReplaceForDate_Force_VoidsPlays()
    {
        using var setup = new Setup();
        using var scope = setup.Db.Scope();
        var service = setup.Create(scope);
        var grid = (await service.GenerateForDate(Today)).Value;
        var playerGrids = scope.ServiceProvider.GetRequiredService<IAnimeGridRepository>();
        await playerGrids.Insert(Guid.NewGuid(), new AnimeGrid(Guid.NewGuid(), grid, []));
        await playerGrids.Insert(Guid.NewGuid(), new AnimeGrid(Guid.NewGuid(), grid, []));

        var replaced = await service.ReplaceForDate(Today, force: true);

        await Assert.That(replaced.IsSuccess).IsTrue();
        await Assert.That(replaced.Value.VoidedPlays).IsEqualTo(2);
        await Assert.That((await service.GetForDate(Today))!.Id).IsEqualTo(replaced.Value.Grid.Id);
    }

    [Test]
    public async Task GenerateForDate_ExistingDate_Fails()
    {
        using var setup = new Setup();
        using var scope = setup.Db.Scope();
        var service = setup.Create(scope);
        await service.GenerateForDate(Today);

        await Assert.That((await service.GenerateForDate(Today)).IsFailed).IsTrue();
    }

    [Test]
    public async Task PossibleMatches_OnePerCell()
    {
        using var setup = new Setup();
        using var scope = setup.Db.Scope();
        var service = setup.Create(scope);
        var grid = (await service.GenerateForDate(Today)).Value;

        var counts = await service.PossibleMatches(grid);

        await Assert.That(counts.Length).IsEqualTo(9);
        foreach (var count in counts)
            await Assert.That(count).IsGreaterThanOrEqualTo(5);
    }

    [Test]
    public async Task GenerateForDate_Hardest_KeepsTheRequestedMinimum()
    {
        using var setup = new Setup();
        // Popular Knowledge Boosts lower a cell's minimum below the grid's on purpose (Popular:500 halves it), so a
        // randomly picked boosted clue made this fail now and then. Without boosts every cell must reach 20.
        setup.Restrictions.PopularKnowledgeBoosts.Clear();
        using var scope = setup.Db.Scope();
        var service = setup.Create(scope);

        var result = await service.GenerateForDate(Today, new GridGenerationRequest(GridGenerationMode.Hardest, 20));

        await Assert.That(result.IsSuccess).IsTrue();
        foreach (var count in await service.PossibleMatches(result.Value))
            await Assert.That(count).IsGreaterThanOrEqualTo(20);
    }

    [Test]
    public async Task GenerateForDate_MinimumOutOfRange_Fails()
    {
        using var setup = new Setup();
        using var scope = setup.Db.Scope();
        var service = setup.Create(scope);

        var result = await service.GenerateForDate(Today, new GridGenerationRequest(GridGenerationMode.Hardest, 0));

        await Assert.That(result.IsFailed).IsTrue();
    }

    [Test]
    public async Task Difficulty_OnePerCell_BetweenZeroAndOne()
    {
        using var setup = new Setup();
        using var scope = setup.Db.Scope();
        var service = setup.Create(scope);
        var grid = (await service.GenerateForDate(Today)).Value;

        var difficulty = await service.Difficulty(grid);

        await Assert.That(difficulty.Cells.Length).IsEqualTo(9);
        foreach (var value in difficulty.Cells.Append(difficulty.Grid))
        {
            await Assert.That(value).IsGreaterThanOrEqualTo(0.0);
            await Assert.That(value).IsLessThanOrEqualTo(1.0);
        }
    }
}
