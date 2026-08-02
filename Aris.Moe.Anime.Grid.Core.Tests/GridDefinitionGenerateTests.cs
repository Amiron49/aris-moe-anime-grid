using Aris.Moe.Anime.Grid.Core.Anime;
using Aris.Moe.Anime.Grid.Core.Grid;

namespace Aris.Moe.Anime.Grid.Core.Tests;

public class GridDefinitionGenerateTests
{
    private const int Minimum = 50;
    private const int Maximum = 1000;

    private static AnimeInfo[] BuildViablePool(int count)
    {
        var pool = new AnimeInfo[count];
        for (var i = 0; i < count; i++)
        {
            pool[i] = new AnimeInfo
            {
                Id = i,
                Title = $"Anime {i}",
                Synonyms = [],
                Year = 2015,
                Format = Format.TV,
                ImageUrl = string.Empty,
                Score = 8.0,
                Top = null,
                Tags = ["action", "comedy", "drama", "fantasy", "romance", "based on a manga"],
                Studios = ["Studio A"],
                Relations = []
            };
        }

        return pool;
    }

    [Test]
    [Arguments(2u)]
    [Arguments(3u)]
    public async Task Generate_WithViablePool_ProducesSquareGrid(uint size)
    {
        var anime = BuildViablePool(300);

        var grid = GridDefinition.Generate(anime, size);

        await Assert.That(grid.Columns.Length).IsEqualTo((int)size);
        await Assert.That(grid.Rows.Length).IsEqualTo((int)size);
        await Assert.That(grid.Slots).IsEqualTo((int)(size * size));
    }

    [Test]
    public async Task Generate_WithViablePool_AllIntersectionsAreViable()
    {
        var anime = BuildViablePool(300);

        var grid = GridDefinition.Generate(anime, 3);

        foreach (var column in grid.Columns)
        foreach (var row in grid.Rows)
        {
            var intersection = anime.Count(a => column.Matches(a) && row.Matches(a));
            await Assert.That(intersection).IsGreaterThanOrEqualTo(Minimum);
            await Assert.That(intersection).IsLessThanOrEqualTo(Maximum);
        }
    }

    [Test]
    public async Task Generate_SizeZero_ReturnsEmptyGrid()
    {
        var grid = GridDefinition.Generate(BuildViablePool(300), 0);

        await Assert.That(grid.Columns.Length).IsEqualTo(0);
        await Assert.That(grid.Rows.Length).IsEqualTo(0);
        await Assert.That(grid.Slots).IsEqualTo(0);
    }

    [Test]
    public async Task Generate_InsufficientData_Throws()
    {
        // Only 10 anime, so no restriction can reach the minimum viable amount.
        var anime = BuildViablePool(10);

        await Assert.That(() => GridDefinition.Generate(anime, 3)).Throws<InvalidOperationException>();
    }
}
