using Aris.Moe.Anime.Grid.Core.Anime;
using Aris.Moe.Anime.Grid.Core.Grid;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Aris.Moe.Anime.Grid.DataAccess.Tests;

public class AnimeGridRepositoryTests
{
    [Test]
    public async Task Insert_Update_Get_RoundTripsState()
    {
        using var db = new TestDatabase();
        var owner = Guid.NewGuid();
        var definition = TestDatabase.SimpleGrid();
        var anime = db.AddAnime(10);
        var grid = new AnimeGrid(Guid.NewGuid(), definition, []);

        using (var scope = db.Scope())
        {
            await scope.ServiceProvider.GetRequiredService<IGridRepository>().Save(definition);
            var repository = scope.ServiceProvider.GetRequiredService<IAnimeGridRepository>();
            await repository.Insert(owner, grid);

            // Cell 0 is "Tag: magic" x "2010s"; the test anime match it. Cell 1 is "TV series" x "2010s".
            var outcome = grid.Guess(0, anime, 64, db.Time.GetUtcNow());
            grid.Guess(1, db.AddAnime(11), 12, db.Time.GetUtcNow());
            await repository.Update(grid);
            await repository.AddGuess(grid.Id, outcome, db.Time.GetUtcNow());
        }

        using (var scope = db.Scope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<IAnimeGridRepository>();
            var loaded = (await repository.Get(owner, definition.Id)).Single();

            await Assert.That(loaded.Id).IsEqualTo(grid.Id);
            await Assert.That(loaded.Entries[0]!.Id).IsEqualTo(10);
            await Assert.That(loaded.CellScores[0]).IsEqualTo(64);
            await Assert.That(loaded.Entries[1]!.Id).IsEqualTo(11);
            await Assert.That(loaded.GuessCount).IsEqualTo(2);

            var context = scope.ServiceProvider.GetRequiredService<GridDbContext>();
            var guess = await context.Guesses.SingleAsync();
            await Assert.That(guess.AnimeId).IsEqualTo(10);
            await Assert.That(guess.CellIndex).IsEqualTo(0);
            await Assert.That(guess.IsCorrect).IsTrue();

            await Assert.That(await repository.Get(Guid.NewGuid(), definition.Id)).IsEmpty();
        }
    }

    [Test]
    public async Task GiveUp_IsPersisted()
    {
        using var db = new TestDatabase();
        var owner = Guid.NewGuid();
        var definition = TestDatabase.SimpleGrid();
        var grid = new AnimeGrid(Guid.NewGuid(), definition, []);

        using (var scope = db.Scope())
        {
            await scope.ServiceProvider.GetRequiredService<IGridRepository>().Save(definition);
            var repository = scope.ServiceProvider.GetRequiredService<IAnimeGridRepository>();
            await repository.Insert(owner, grid);
            grid.GiveUp(db.Time.GetUtcNow());
            await repository.Update(grid);
        }

        using (var scope = db.Scope())
        {
            var loaded = await scope.ServiceProvider.GetRequiredService<IAnimeGridRepository>().Get(grid.Id);
            await Assert.That(loaded!.GaveUp).IsTrue();
            await Assert.That(loaded.IsFinished).IsTrue();
            await Assert.That(loaded.FinishedAt).IsEqualTo(db.Time.GetUtcNow());
        }
    }

    [Test]
    public async Task MissingAnime_BecomesPlaceholderWorthZero()
    {
        using var db = new TestDatabase();
        var owner = Guid.NewGuid();
        var definition = TestDatabase.SimpleGrid();
        var grid = new AnimeGrid(Guid.NewGuid(), definition, []);

        using (var scope = db.Scope())
        {
            await scope.ServiceProvider.GetRequiredService<IGridRepository>().Save(definition);
            var repository = scope.ServiceProvider.GetRequiredService<IAnimeGridRepository>();
            await repository.Insert(owner, grid);
            grid.Guess(0, db.AddAnime(10), 80, db.Time.GetUtcNow());
            await repository.Update(grid);
        }

        // The anime disappears after a data update.
        db.KnownAnime.Remove(10);

        using (var scope = db.Scope())
        {
            var loaded = await scope.ServiceProvider.GetRequiredService<IAnimeGridRepository>().Get(grid.Id);
            await Assert.That(loaded!.Entries[0]).IsEqualTo(AnimeInfo.UnresolveAbleAnime);
            await Assert.That(loaded.Grade().Total).IsEqualTo(0);
        }
    }
}
