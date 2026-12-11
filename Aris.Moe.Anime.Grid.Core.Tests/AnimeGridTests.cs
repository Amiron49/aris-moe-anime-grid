using Aris.Moe.Anime.Grid.Core.Anime;
using Aris.Moe.Anime.Grid.Core.Errors;
using Aris.Moe.Anime.Grid.Core.Grid;
using NSubstitute;
using FluentResults;

namespace Aris.Moe.Anime.Grid.Core.Tests;

public class AnimeGridTests
{
    private static AnimeGrid OneCellGrid()
    {
        var col = Substitute.For<IAnimeRestriction>();
        var row = Substitute.For<IAnimeRestriction>();
        col.Matches(Arg.Any<AnimeInfo>()).Returns(true);
        row.Matches(Arg.Any<AnimeInfo>()).Returns(true);
        return new AnimeGrid(Guid.NewGuid(), new GridDefinition(Guid.Empty, (col, row)), []);
    }

    [Test]
    public async Task WithChangesAllowed_AFilledCell_CanBePickedAgain_EvenOnceFinished()
    {
        var grid = OneCellGrid();
        var now = DateTimeOffset.UnixEpoch;
        await Assert.That(grid.Guess(0, CreateAnime(1), 40, now, allowChanges: true).Correct).IsTrue();
        await Assert.That(grid.IsFinished).IsTrue();

        // Without changes allowed (a day's grid) it stays locked.
        await Assert.That(grid.Check(0, CreateAnime(2)).Counted).IsFalse();

        var again = grid.Guess(0, CreateAnime(2), 70, now, allowChanges: true);
        await Assert.That(again.Correct).IsTrue();
        await Assert.That(grid.Entries[0]!.Id).IsEqualTo(2);
        await Assert.That(grid.Grade().Total).IsEqualTo(70);
        await Assert.That(grid.GuessCount).IsEqualTo(2);

        // The same anime again isn't a guess.
        await Assert.That(grid.Guess(0, CreateAnime(2), 70, now, allowChanges: true).Counted).IsFalse();
    }

    [Test]
    public async Task Clear_EmptiesACell_AndReopensTheGrid_ButNotAfterGivingUp()
    {
        var grid = OneCellGrid();
        var now = DateTimeOffset.UnixEpoch;
        grid.Guess(0, CreateAnime(1), 40, now, allowChanges: true);

        await Assert.That(grid.Clear(0).IsSuccess).IsTrue();
        await Assert.That(grid.Entries[0]).IsNull();
        await Assert.That(grid.IsFinished).IsFalse();
        await Assert.That(grid.FinishedAt).IsNull();
        await Assert.That(grid.Grade().Total).IsEqualTo(0);
        await Assert.That(grid.Clear(0).IsFailed).IsTrue();
    }

    [Test]
    public async Task Clear_AfterGivingUp_Fails()
    {
        var grid = OneCellGrid();
        grid.Guess(0, CreateAnime(1), 40, DateTimeOffset.UnixEpoch, allowChanges: true);
        grid.Clear(0);
        grid.GiveUp(DateTimeOffset.UnixEpoch);
        await Assert.That(grid.Check(0, CreateAnime(2), allowChanges: true).Counted).IsFalse();
        await Assert.That(grid.Clear(0).IsFailed).IsTrue();
    }

    [Test]
    public async Task TrySet_ValidIndexAndMatchingAnime_ReturnsSuccess()
    {
        var col = Substitute.For<IAnimeRestriction>();
        var row = Substitute.For<IAnimeRestriction>();
        col.Matches(Arg.Any<AnimeInfo>()).Returns(true);
        row.Matches(Arg.Any<AnimeInfo>()).Returns(true);
        var gridDef = new GridDefinition(Guid.Empty, (col, row));
        var animeGrid = new AnimeGrid(Guid.NewGuid(), gridDef, []);
        var anime = CreateAnime(1);

        var result = animeGrid.TrySet(0, anime);

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(animeGrid.Entries[0]).IsEqualTo(anime);
    }

    [Test]
    public async Task TrySet_InvalidIndex_ReturnsFailureWithUserFacingError()
    {
        var col = Substitute.For<IAnimeRestriction>();
        var row = Substitute.For<IAnimeRestriction>();
        var gridDef = new GridDefinition(Guid.Empty, (col, row));
        var animeGrid = new AnimeGrid(Guid.NewGuid(), gridDef, []);
        var anime = CreateAnime(1);

        var result = animeGrid.TrySet(1, anime);

        await Assert.That(result.IsFailed).IsTrue();
        await Assert.That(result.Errors.Any(e => e is UserFacingError)).IsTrue();
        await Assert.That(result.Errors.OfType<UserFacingError>().First().Message).IsEqualTo("The selected slot is out of bounds.");
    }

    [Test]
    public async Task TrySet_DuplicateAnime_ReturnsFailureWithUserFacingError()
    {
        var col1 = Substitute.For<IAnimeRestriction>();
        var col2 = Substitute.For<IAnimeRestriction>();
        var row1 = Substitute.For<IAnimeRestriction>();
        var row2 = Substitute.For<IAnimeRestriction>();
        col1.Matches(Arg.Any<AnimeInfo>()).Returns(true);
        col2.Matches(Arg.Any<AnimeInfo>()).Returns(true);
        row1.Matches(Arg.Any<AnimeInfo>()).Returns(true);
        row2.Matches(Arg.Any<AnimeInfo>()).Returns(true);
        var gridDef = new GridDefinition(Guid.Empty, (col1, row1), (col2, row2));
        var animeGrid = new AnimeGrid(Guid.NewGuid(), gridDef, []);
        var anime = CreateAnime(1);
        
        animeGrid.TrySet(0, anime);
        var result = animeGrid.TrySet(1, anime);

        await Assert.That(result.IsFailed).IsTrue();
        await Assert.That(result.Errors.Any(e => e is UserFacingError)).IsTrue();
        await Assert.That(result.Errors.OfType<UserFacingError>().First().Message).IsEqualTo("'Anime 1' is already in the grid.");
    }

    [Test]
    public async Task TrySet_DoesNotMatchColumnRestriction_ReturnsFailureWithUserFacingError()
    {
        var col = Substitute.For<IAnimeRestriction>();
        var row = Substitute.For<IAnimeRestriction>();
        col.Matches(Arg.Any<AnimeInfo>()).Returns(false);
        row.Matches(Arg.Any<AnimeInfo>()).Returns(true);
        col.Explain().Returns("Column restriction description");
        var gridDef = new GridDefinition(Guid.Empty, (col, row));
        var animeGrid = new AnimeGrid(Guid.NewGuid(), gridDef, []);
        var anime = CreateAnime(1);

        var result = animeGrid.TrySet(0, anime);

        await Assert.That(result.IsFailed).IsTrue();
        await Assert.That(result.Errors.Any(e => e is UserFacingError)).IsTrue();
        await Assert.That(result.Errors.OfType<UserFacingError>().First().Message).IsEqualTo("'Anime 1' does not match the column requirement Column restriction description.");
    }

    [Test]
    public async Task TrySet_DoesNotMatchRowRestriction_ReturnsFailureWithUserFacingError()
    {
        var col = Substitute.For<IAnimeRestriction>();
        var row = Substitute.For<IAnimeRestriction>();
        col.Matches(Arg.Any<AnimeInfo>()).Returns(true);
        row.Matches(Arg.Any<AnimeInfo>()).Returns(false);
        row.Explain().Returns("Row restriction description");
        var gridDef = new GridDefinition(Guid.Empty, (col, row));
        var animeGrid = new AnimeGrid(Guid.NewGuid(), gridDef, []);
        var anime = CreateAnime(1);

        var result = animeGrid.TrySet(0, anime);

        await Assert.That(result.IsFailed).IsTrue();
        await Assert.That(result.Errors.Any(e => e is UserFacingError)).IsTrue();
        await Assert.That(result.Errors.OfType<UserFacingError>().First().Message).IsEqualTo("'Anime 1' does not match the row requirement Row restriction description.");
    }

    private static AnimeInfo CreateAnime(int id) => new()
    {
        Id = id,
        Title = $"Anime {id}",
        Synonyms = [],
        Year = 2020,
        Format = Format.TV,
        ImageUrl = "",
        Tags = [],
        Studios = [],
        Relations = []
    };
}
