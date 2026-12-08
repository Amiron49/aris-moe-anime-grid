using Aris.Moe.Anime.Grid.Core.Grid;
using Aris.Moe.Anime.Grid.Core.Players;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Aris.Moe.Anime.Grid.DataAccess.Tests;

public class PlayerRepositoryTests
{
    private static readonly DateOnly Date = new(2026, 12, 8);

    /// <summary>
    /// A daily grid for <see cref="Date"/> played by <paramref name="owner"/>, with cell 0 filled and one guess.
    /// </summary>
    private static async Task<AnimeGrid> PlayedGrid(TestDatabase db, Guid owner, bool finish = false)
    {
        var definition = TestDatabase.SimpleGrid();
        var grid = new AnimeGrid(Guid.NewGuid(), definition, []);
        using var scope = db.Scope();
        var grids = scope.ServiceProvider.GetRequiredService<IGridRepository>();
        await grids.Save(definition);
        await grids.AssignToDate(definition.Id, Date);

        var repository = scope.ServiceProvider.GetRequiredService<IAnimeGridRepository>();
        await repository.Insert(owner, grid);
        var outcome = grid.Guess(0, db.AddAnime(10, "Frieren"), 64, db.Time.GetUtcNow());
        if (finish)
            grid.GiveUp(db.Time.GetUtcNow());
        await repository.Update(grid);
        await repository.AddGuess(grid.Id, outcome, db.Time.GetUtcNow());
        return grid;
    }

    [Test]
    public async Task Touch_CreatesThePlayerOnce_AndUpdatesLastSeenAtAtMostDaily()
    {
        using var db = new TestDatabase();
        var id = Guid.NewGuid();
        var start = db.Time.GetUtcNow();

        using (var scope = db.Scope())
        {
            var players = scope.ServiceProvider.GetRequiredService<IPlayerRepository>();
            await players.Touch(id, start, TimeSpan.FromDays(1));
            await players.Touch(id, start.AddHours(5), TimeSpan.FromDays(1));
            var player = await players.Get(id);
            await Assert.That(player!.CreatedAt).IsEqualTo(start);
            await Assert.That(player.LastSeenAt).IsEqualTo(start);
        }

        using (var scope = db.Scope())
        {
            var players = scope.ServiceProvider.GetRequiredService<IPlayerRepository>();
            await players.Touch(id, start.AddDays(2), TimeSpan.FromDays(1));
            await Assert.That((await players.Get(id))!.LastSeenAt).IsEqualTo(start.AddDays(2));
        }
    }

    [Test]
    public async Task GetGrids_HasDateScoresAndState()
    {
        using var db = new TestDatabase();
        var owner = Guid.NewGuid();
        await PlayedGrid(db, owner, finish: true);
        await PlayedGrid(db, Guid.NewGuid());

        using var scope = db.Scope();
        var grids = await scope.ServiceProvider.GetRequiredService<IPlayerRepository>().GetGrids(owner);

        await Assert.That(grids.Count).IsEqualTo(1);
        var grid = grids[0];
        await Assert.That(grid.Date).IsEqualTo(Date);
        await Assert.That(grid.IsFinished).IsTrue();
        await Assert.That(grid.GaveUp).IsTrue();
        await Assert.That(grid.GuessCount).IsEqualTo(1);
        await Assert.That(grid.CellScores.Length).IsEqualTo(4);
        await Assert.That(grid.CellScores[0]).IsEqualTo(64);
        await Assert.That(grid.TotalScore).IsEqualTo(64);
    }

    [Test]
    public async Task Export_ContainsGridsEntriesAndGuesses()
    {
        using var db = new TestDatabase();
        var owner = Guid.NewGuid();
        await PlayedGrid(db, owner);

        using var scope = db.Scope();
        var players = scope.ServiceProvider.GetRequiredService<IPlayerRepository>();
        await players.Touch(owner, db.Time.GetUtcNow(), TimeSpan.FromDays(1));
        var export = await players.Export(owner);

        await Assert.That(export!.Player.Id).IsEqualTo(owner);
        var grid = export.Grids.Single();
        await Assert.That(grid.Date).IsEqualTo(Date);
        await Assert.That(grid.Entries.Single().AnimeTitle).IsEqualTo("Frieren");
        await Assert.That(grid.Guesses.Single().IsCorrect).IsTrue();

        await Assert.That(await players.Export(Guid.NewGuid())).IsNull();
    }

    [Test]
    public async Task Delete_RemovesThePlayerAndAllTheirData_ButNoOneElses()
    {
        using var db = new TestDatabase();
        var owner = Guid.NewGuid();
        var other = Guid.NewGuid();
        await PlayedGrid(db, owner);
        var otherGrid = await PlayedGrid(db, other);

        using (var scope = db.Scope())
        {
            var players = scope.ServiceProvider.GetRequiredService<IPlayerRepository>();
            await players.Touch(owner, db.Time.GetUtcNow(), TimeSpan.FromDays(1));
            await Assert.That(await players.Delete(owner)).IsTrue();
            await Assert.That(await players.Delete(owner)).IsFalse();
        }

        using (var scope = db.Scope())
        {
            var context = scope.ServiceProvider.GetRequiredService<GridDbContext>();
            await Assert.That(await context.Players.CountAsync()).IsEqualTo(0);
            await Assert.That(await context.AnimeGrids.Select(g => g.Id).ToListAsync()).IsEquivalentTo([otherGrid.Id]);
            await Assert.That(await context.AnimeGridOwners.CountAsync()).IsEqualTo(1);
            await Assert.That(await context.AnimeGridEntries.CountAsync()).IsEqualTo(1);
            await Assert.That(await context.Guesses.CountAsync()).IsEqualTo(1);
        }
    }

    [Test]
    public async Task DeleteInactive_RemovesOnlyPlayersNotSeenSinceTheCutoff()
    {
        using var db = new TestDatabase();
        var old = Guid.NewGuid();
        var recent = Guid.NewGuid();
        await PlayedGrid(db, old);
        var now = db.Time.GetUtcNow();

        using (var scope = db.Scope())
        {
            var players = scope.ServiceProvider.GetRequiredService<IPlayerRepository>();
            await players.Touch(old, now.AddYears(-3), TimeSpan.FromDays(1));
            await players.Touch(recent, now.AddDays(-10), TimeSpan.FromDays(1));

            await Assert.That(await players.DeleteInactive(now.AddYears(-2))).IsEqualTo(1);
        }

        using (var scope = db.Scope())
        {
            var context = scope.ServiceProvider.GetRequiredService<GridDbContext>();
            await Assert.That(await context.Players.Select(p => p.Id).ToListAsync()).IsEquivalentTo([recent]);
            await Assert.That(await context.AnimeGrids.CountAsync()).IsEqualTo(0);
        }
    }
}
