using Aris.Moe.Anime.Grid.Core.Anime;
using Aris.Moe.Anime.Grid.Core.Errors;
using Aris.Moe.Anime.Grid.Core.Grid;
using NSubstitute;
using FluentResults;

namespace Aris.Moe.Anime.Grid.Core.Tests;

public class AnimeGridTests
{
    [Test]
    public async Task TrySet_ValidIndexAndMatchingAnime_ReturnsSuccess()
    {
        var col = Substitute.For<IAnimeRestriction>();
        var row = Substitute.For<IAnimeRestriction>();
        col.Matches(Arg.Any<AnimeInfo>()).Returns(true);
        row.Matches(Arg.Any<AnimeInfo>()).Returns(true);
        var gridDef = new GridDefinition(0, (col, row));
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
        var gridDef = new GridDefinition(0, (col, row));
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
        var gridDef = new GridDefinition(0, (col1, row1), (col2, row2));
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
        var gridDef = new GridDefinition(0, (col, row));
        var animeGrid = new AnimeGrid(Guid.NewGuid(), gridDef, []);
        var anime = CreateAnime(1);

        var result = animeGrid.TrySet(0, anime);

        await Assert.That(result.IsFailed).IsTrue();
        await Assert.That(result.Errors.Any(e => e is UserFacingError)).IsTrue();
        await Assert.That(result.Errors.OfType<UserFacingError>().First().Message).IsEqualTo("'Anime 1' does not match the column requirement.");
        await Assert.That(result.Errors.Any(e => e.Message.Contains("Column restriction description"))).IsTrue();
    }

    [Test]
    public async Task TrySet_DoesNotMatchRowRestriction_ReturnsFailureWithUserFacingError()
    {
        var col = Substitute.For<IAnimeRestriction>();
        var row = Substitute.For<IAnimeRestriction>();
        col.Matches(Arg.Any<AnimeInfo>()).Returns(true);
        row.Matches(Arg.Any<AnimeInfo>()).Returns(false);
        row.Explain().Returns("Row restriction description");
        var gridDef = new GridDefinition(0, (col, row));
        var animeGrid = new AnimeGrid(Guid.NewGuid(), gridDef, []);
        var anime = CreateAnime(1);

        var result = animeGrid.TrySet(0, anime);

        await Assert.That(result.IsFailed).IsTrue();
        await Assert.That(result.Errors.Any(e => e is UserFacingError)).IsTrue();
        await Assert.That(result.Errors.OfType<UserFacingError>().First().Message).IsEqualTo("'Anime 1' does not match the row requirement.");
        await Assert.That(result.Errors.Any(e => e.Message.Contains("Row restriction description"))).IsTrue();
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
