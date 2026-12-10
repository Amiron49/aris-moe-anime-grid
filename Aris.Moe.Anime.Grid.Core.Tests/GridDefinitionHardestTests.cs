using Aris.Moe.Anime.Grid.Core.Anime;
using Aris.Moe.Anime.Grid.Core.Grid;
using Format = Aris.Moe.Anime.Grid.Core.Anime.Format;

namespace Aris.Moe.Anime.Grid.Core.Tests;

public class GridDefinitionHardestTests
{
    private const int Minimum = 10;
    private const int Maximum = 400;

    private static readonly HardestGridOptions Hardest = new();

    /// <summary>
    /// 400 anime ranked 1..400. Some tags only appear on well-known anime, others only on obscure ones.
    /// </summary>
    private static AnimeInfo[] Pool()
    {
        string[] tagPool = ["action", "comedy", "drama", "fantasy", "romance", "school", "magic", "isekai"];
        var list = new List<AnimeInfo>();
        for (var i = 0; i < 400; i++)
        {
            var tags = new List<string> { tagPool[i % 8], tagPool[(i + 3) % 8], tagPool[(i + 5) % 8] };
            tags.Add(i % 2 == 0 ? "based on a manga" : "original work");
            if (i < 150) tags.Add("mainstream");
            if (i >= 250) tags.Add("niche");
            if (i >= 300) tags.Add("deep cut");

            list.Add(new AnimeInfo
            {
                Id = i + 1,
                Title = $"Anime {i}",
                Synonyms = [],
                Year = i % 2 == 0 ? 2015 : 2005,
                Format = i % 3 == 0 ? Format.Movie : Format.TV,
                ImageUrl = string.Empty,
                Score = 6 + i % 4,
                Top = i + 1,
                Tags = tags.ToArray(),
                Studios = [i % 4 == 0 ? "studio a" : "studio b"],
                Relations = []
            });
        }

        return list.ToArray();
    }

    private static double Obscurity(AnimeInfo anime) => (anime.Top!.Value - 1) / 399.0;

    private static GridGenerationOptions Options(int seed) => new()
    {
        Size = 3,
        MinMatchesPerCell = Minimum,
        MaxMatchesPerCell = Maximum,
        MinWellKnownMatches = 0,
        Random = new Random(seed)
    };

    private static double DifficultyOf(AnimeInfo[] pool, GridDefinition grid)
    {
        var cells = new List<double>();
        foreach (var column in grid.Columns)
        foreach (var row in grid.Rows)
            cells.Add(GridDifficulty.Cell(pool.Where(a => column.Matches(a) && row.Matches(a)), Obscurity, Hardest, Maximum));
        return GridDifficulty.Grid(cells, Hardest);
    }

    [Test]
    public async Task GenerateHardest_KeepsEveryCellWithinTheLimits()
    {
        var pool = Pool();

        var grid = GridDefinition.GenerateHardest(pool, Options(1), Hardest, Obscurity);

        await Assert.That(grid.Columns.Length).IsEqualTo(3);
        await Assert.That(grid.Rows.Length).IsEqualTo(3);
        foreach (var column in grid.Columns)
        foreach (var row in grid.Rows)
        {
            var size = pool.Count(a => column.Matches(a) && row.Matches(a));
            await Assert.That(size).IsGreaterThanOrEqualTo(Minimum);
            await Assert.That(size).IsLessThanOrEqualTo(Maximum);
        }
    }

    [Test]
    public async Task GenerateHardest_IsHarderThanAnyNormalGrid()
    {
        var pool = Pool();

        var hardest = DifficultyOf(pool, GridDefinition.GenerateHardest(pool, Options(1), Hardest, Obscurity));
        var normal = Enumerable.Range(0, 20).Max(seed => DifficultyOf(pool, GridDefinition.Generate(pool, Options(seed))));

        await Assert.That(hardest).IsGreaterThanOrEqualTo(normal);
    }

    [Test]
    public async Task GenerateHardest_ReportsTheDifficultyOfTheGridItReturns()
    {
        var pool = Pool();

        var (grid, difficulty) = GridDefinition.GenerateHardestWithDifficulty(pool, Options(2), Hardest, Obscurity);

        await Assert.That(difficulty).IsEqualTo(DifficultyOf(pool, grid)).Within(1e-9);
    }

    [Test]
    public async Task GenerateHardest_AvoidsCluesWhoseAnswersAreWellKnown()
    {
        var pool = Pool();

        var grid = GridDefinition.GenerateHardest(pool, Options(3), Hardest, Obscurity);

        await Assert.That(grid.Restrictions.Any(r => r.Identity.Contains("mainstream", StringComparison.OrdinalIgnoreCase)))
            .IsFalse();
    }

    [Test]
    public async Task GenerateHardest_InsufficientData_Throws()
    {
        var pool = Pool().Take(5).ToArray();

        await Assert.That(() => GridDefinition.GenerateHardest(pool, Options(1), Hardest, Obscurity))
            .Throws<InvalidOperationException>();
    }

    [Test]
    public async Task CellDifficulty_OneFamousAnswerMakesACellEasy()
    {
        var pool = Pool();
        var obscure = pool.Skip(300).Take(20).ToArray();
        var withFamous = obscure.Skip(1).Append(pool[0]).ToArray();

        var hard = GridDifficulty.Cell(obscure, Obscurity, Hardest, Maximum);
        var easier = GridDifficulty.Cell(withFamous, Obscurity, Hardest, Maximum);

        await Assert.That(easier).IsLessThan(hard);
    }

    [Test]
    public async Task CellDifficulty_FewerAnswersIsHarder()
    {
        var pool = Pool();
        var many = pool.Skip(300).Take(100).ToArray();
        var few = many.Take(10).ToArray();

        await Assert.That(GridDifficulty.Cell(few, Obscurity, Hardest, Maximum))
            .IsGreaterThan(GridDifficulty.Cell(many, Obscurity, Hardest, Maximum));
    }

    [Test]
    public async Task GridDifficulty_EasiestCellDragsTheGridDown()
    {
        var even = GridDifficulty.Grid([0.5, 0.5, 0.5, 0.5], Hardest);
        var oneEasy = GridDifficulty.Grid([0.6, 0.6, 0.6, 0.2], Hardest);

        await Assert.That(oneEasy).IsLessThan(even);
    }
}
