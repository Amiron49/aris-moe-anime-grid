using Aris.Moe.Anime.Grid.Core.Grid;
using Aris.Moe.Anime.Grid.Core.Grid.Restriction;
using Microsoft.Extensions.DependencyInjection;

namespace Aris.Moe.Anime.Grid.DataAccess.Tests;

public class GridRepositoryTests
{
    private static readonly DateOnly Day = new(2026, 12, 8);

    [Test]
    public async Task Save_AndGet_RoundTripsRestrictions_AndSetsCreatedAt()
    {
        using var db = new TestDatabase();
        var grid = TestDatabase.SimpleGrid();

        using (var scope = db.Scope())
            await scope.ServiceProvider.GetRequiredService<IGridRepository>().Save(grid);

        using (var scope = db.Scope())
        {
            var loaded = await scope.ServiceProvider.GetRequiredService<IGridRepository>().Get(grid.Id);
            await Assert.That(loaded).IsNotNull();
            await Assert.That(loaded!.Restrictions.Select(r => r.Identity)).IsEquivalentTo(grid.Restrictions.Select(r => r.Identity));
            await Assert.That(loaded.Columns[1]).IsTypeOf<Core.Grid.Restriction.Format>();

            var context = scope.ServiceProvider.GetRequiredService<GridDbContext>();
            await Assert.That((await context.GridDefinitions.FindAsync(grid.Id))!.CreatedAt).IsEqualTo(db.Time.GetUtcNow());
        }
    }

    [Test]
    public async Task AssignToDate_OnlyOncePerDate_AndOncePerGrid()
    {
        using var db = new TestDatabase();
        using var scope = db.Scope();
        var repository = scope.ServiceProvider.GetRequiredService<IGridRepository>();
        var first = TestDatabase.SimpleGrid();
        var second = TestDatabase.SimpleGrid();
        await repository.Save(first);
        await repository.Save(second);

        await Assert.That(await repository.AssignToDate(first.Id, Day)).IsTrue();
        await Assert.That(await repository.AssignToDate(second.Id, Day)).IsFalse();
        await Assert.That(await repository.AssignToDate(first.Id, Day.AddDays(1))).IsFalse();
        await Assert.That((await repository.GetByDate(Day))!.Id).IsEqualTo(first.Id);
    }

    [Test]
    public async Task ReplaceForDate_ReplacesUnplayedGrid()
    {
        using var db = new TestDatabase();
        using var scope = db.Scope();
        var repository = scope.ServiceProvider.GetRequiredService<IGridRepository>();
        var original = TestDatabase.SimpleGrid();
        await repository.Save(original);
        await repository.AssignToDate(original.Id, Day);

        var replacement = TestDatabase.SimpleGrid();
        await repository.ReplaceForDate(Day, replacement);

        await Assert.That((await repository.GetByDate(Day))!.Id).IsEqualTo(replacement.Id);
        await Assert.That(await repository.Get(original.Id)).IsNull();
    }

    [Test]
    public async Task ReplaceForDate_PlayedGrid_Throws()
    {
        using var db = new TestDatabase();
        using var scope = db.Scope();
        var repository = scope.ServiceProvider.GetRequiredService<IGridRepository>();
        var grids = scope.ServiceProvider.GetRequiredService<IAnimeGridRepository>();
        var original = TestDatabase.SimpleGrid();
        await repository.Save(original);
        await repository.AssignToDate(original.Id, Day);
        await grids.Insert(Guid.NewGuid(), new AnimeGrid(Guid.NewGuid(), original, []));

        await Assert.That(await repository.HasBeenPlayed(original.Id)).IsTrue();
        await Assert.That(() => repository.ReplaceForDate(Day, TestDatabase.SimpleGrid())).Throws<GridAlreadyPlayedException>();
    }

    [Test]
    public async Task GetRestrictionsUsedBetween_AndSchedule()
    {
        using var db = new TestDatabase();
        using var scope = db.Scope();
        var repository = scope.ServiceProvider.GetRequiredService<IGridRepository>();
        for (var i = 0; i < 3; i++)
        {
            var grid = new GridDefinition(null, (new Tag($"tag{i}"), new Studio($"studio{i}")));
            await repository.Save(grid);
            await repository.AssignToDate(grid.Id, Day.AddDays(i));
        }

        var used = await repository.GetRestrictionsUsedBetween(Day, Day.AddDays(2), except: Day.AddDays(1));
        await Assert.That(used.Select(r => r.Identity)).IsEquivalentTo(["Tag:tag0", "Studio:studio0", "Tag:tag2", "Studio:studio2"]);

        var schedule = await repository.GetSchedule(Day.AddDays(1), Day.AddDays(5));
        await Assert.That(schedule.Select(s => s.Date)).IsEquivalentTo([Day.AddDays(1), Day.AddDays(2)]);
    }
}
