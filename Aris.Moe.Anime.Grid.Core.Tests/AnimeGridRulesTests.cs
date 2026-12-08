using Aris.Moe.Anime.Grid.Core.Anime;
using Aris.Moe.Anime.Grid.Core.Grid;
using Aris.Moe.Anime.Grid.Core.Scoring;
using NSubstitute;

namespace Aris.Moe.Anime.Grid.Core.Tests;

public class AnimeGridRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);

    private static AnimeInfo Anime(int id) => new()
    {
        Id = id, Title = $"Anime {id}", Synonyms = [], Year = 2020, Format = Format.TV, ImageUrl = "",
        Tags = [], Studios = [], Relations = []
    };

    /// <summary>
    /// 2x2 grid where anime with an even ID match every cell and odd IDs match nothing.
    /// </summary>
    private static AnimeGrid EvenGrid()
    {
        IAnimeRestriction Even()
        {
            var r = Substitute.For<IAnimeRestriction>();
            r.Matches(Arg.Any<AnimeInfo>()).Returns(c => c.Arg<AnimeInfo>().Id % 2 == 0);
            r.Explain().Returns("Even");
            return r;
        }

        return new AnimeGrid(Guid.NewGuid(), new GridDefinition(null, (Even(), Even()), (Even(), Even())), []);
    }

    [Test]
    public async Task CorrectGuess_FillsCell_CountsAndStoresScore()
    {
        var grid = EvenGrid();

        var outcome = grid.Guess(0, Anime(2), 73, Now);

        await Assert.That(outcome.Correct).IsTrue();
        await Assert.That(outcome.Counted).IsTrue();
        await Assert.That(grid.GuessCount).IsEqualTo(1);
        await Assert.That(grid.Entries[0]!.Id).IsEqualTo(2);
        await Assert.That(grid.CellScores[0]).IsEqualTo(73);
    }

    [Test]
    public async Task WrongGuess_IsCounted_ButDoesNotFill()
    {
        var grid = EvenGrid();

        var outcome = grid.Guess(0, Anime(3), 50, Now);

        await Assert.That(outcome.Correct).IsFalse();
        await Assert.That(outcome.Counted).IsTrue();
        await Assert.That(grid.GuessCount).IsEqualTo(1);
        await Assert.That(grid.Entries[0]).IsNull();
    }

    [Test]
    public async Task OutOfBounds_IsNotCounted()
    {
        var grid = EvenGrid();

        var outcome = grid.Guess(9, Anime(2), 50, Now);

        await Assert.That(outcome.Counted).IsFalse();
        await Assert.That(grid.GuessCount).IsEqualTo(0);
    }

    [Test]
    public async Task FilledCell_IsLocked()
    {
        var grid = EvenGrid();
        grid.Guess(0, Anime(2), 10, Now);

        var outcome = grid.Guess(0, Anime(4), 90, Now);

        await Assert.That(outcome.Correct).IsFalse();
        await Assert.That(outcome.Counted).IsFalse();
        await Assert.That(grid.Entries[0]!.Id).IsEqualTo(2);
        await Assert.That(grid.CellScores[0]).IsEqualTo(10);
    }

    [Test]
    public async Task AnimeAlreadyInGrid_CountsAsWrongGuess()
    {
        var grid = EvenGrid();
        grid.Guess(0, Anime(2), 10, Now);

        var outcome = grid.Guess(1, Anime(2), 10, Now);

        await Assert.That(outcome.Correct).IsFalse();
        await Assert.That(outcome.Counted).IsTrue();
        await Assert.That(grid.GuessCount).IsEqualTo(2);
    }

    [Test]
    public async Task FillingEveryCell_FinishesGrid_AndRejectsFurtherGuesses()
    {
        var grid = EvenGrid();
        for (var i = 0; i < 4; i++)
            grid.Guess(i, Anime((i + 1) * 2), 25, Now);

        await Assert.That(grid.IsFinished).IsTrue();
        await Assert.That(grid.FinishedAt).IsEqualTo(Now);
        await Assert.That(grid.Grade().Total).IsEqualTo(100);

        var outcome = grid.Guess(0, Anime(20), 10, Now);
        await Assert.That(outcome.Counted).IsFalse();
        await Assert.That(grid.GuessCount).IsEqualTo(4);
    }

    [Test]
    public async Task GiveUp_FinishesGrid_EmptyCellsScoreZero()
    {
        var grid = EvenGrid();
        grid.Guess(0, Anime(2), 60, Now);

        var result = grid.GiveUp(Now);

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(grid.IsFinished).IsTrue();
        await Assert.That(grid.GaveUp).IsTrue();
        var score = grid.Grade();
        await Assert.That(score.Total).IsEqualTo(60);
        await Assert.That(score.Cells).IsEquivalentTo(new int?[] { 60, null, null, null });

        await Assert.That(grid.Guess(1, Anime(4), 10, Now).Counted).IsFalse();
        await Assert.That(grid.GiveUp(Now).IsFailed).IsTrue();
    }

    [Test]
    public async Task CellScore_IsClampedTo0To100()
    {
        var grid = EvenGrid();
        grid.Guess(0, Anime(2), 250, Now);
        grid.Guess(1, Anime(4), -5, Now);

        await Assert.That(grid.CellScores[0]).IsEqualTo(100);
        await Assert.That(grid.CellScores[1]).IsEqualTo(0);
    }

    [Test]
    public async Task Grade_PlaceholderWithoutScore_CountsZero()
    {
        var grid = new AnimeGrid(Guid.NewGuid(), EvenGrid().GridDefinition, [AnimeInfo.UnresolveAbleAnime], [null], 1, false, null);

        await Assert.That(grid.Grade().Cells[0]).IsEqualTo(0);
        await Assert.That(grid.Grade().Total).IsEqualTo(0);
    }
}
