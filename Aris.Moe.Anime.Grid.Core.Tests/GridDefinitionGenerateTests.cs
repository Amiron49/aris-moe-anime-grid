using Aris.Moe.Anime.Grid.Core.Anime;
using Aris.Moe.Anime.Grid.Core.Daily;
using Aris.Moe.Anime.Grid.Core.Grid;
using Aris.Moe.Anime.Grid.Core.Grid.Restriction;
using Format = Aris.Moe.Anime.Grid.Core.Anime.Format;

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

public class GridDefinitionGenerationRulesTests
{
    private static int _nextId;

    private static AnimeInfo Anime(int year = 2015, Format format = Format.TV, double? score = 8.0, int? top = null,
        string[]? tags = null, string[]? studios = null, int? popularityRank = null) => new()
    {
        Id = Interlocked.Increment(ref _nextId),
        Title = "Anime",
        Synonyms = [],
        Year = year,
        Format = format,
        ImageUrl = string.Empty,
        Score = score,
        Top = top,
        Tags = tags ?? [],
        Studios = studios ?? [],
        Relations = [],
        PopularityRank = popularityRank
    };

    /// <summary>
    /// 400 anime spread over two decades, two formats, two sources, many tags and a few studios, so lots of
    /// combinations are viable.
    /// </summary>
    private static AnimeInfo[] RichPool()
    {
        string[] tagPool = ["action", "comedy", "drama", "fantasy", "romance", "school", "magic", "isekai"];
        var list = new List<AnimeInfo>();
        for (var i = 0; i < 400; i++)
        {
            var tags = new List<string> { tagPool[i % 8], tagPool[(i + 3) % 8], tagPool[(i + 5) % 8] };
            tags.Add(i % 2 == 0 ? "based on a manga" : "original work");
            list.Add(Anime(
                year: i % 2 == 0 ? 2015 : 2005,
                format: i % 3 == 0 ? Format.Movie : Format.TV,
                score: 6 + i % 4,
                top: i + 1,
                tags: tags.ToArray(),
                studios: [i % 4 == 0 ? "studio a" : "studio b"],
                popularityRank: i + 1));
        }

        return list.ToArray();
    }

    private static GridGenerationOptions Options(int seed) => new()
    {
        Size = 3,
        MinMatchesPerCell = 10,
        MaxMatchesPerCell = 400,
        MinWellKnownMatches = 0,
        Random = new Random(seed)
    };

    [Test]
    public async Task Generate_NeverUsesSeasons()
    {
        // Every anime has a season, so a Season restriction would be viable if it were still a candidate.
        var seasons = new[] { AiringSeason.Winter, AiringSeason.Spring, AiringSeason.Summer, AiringSeason.Fall };
        var pool = RichPool();
        for (var i = 0; i < pool.Length; i++)
            pool[i].Season = seasons[i % 4];

        for (var seed = 0; seed < 50; seed++)
        {
            var grid = GridDefinition.Generate(pool, Options(seed));
            await Assert.That(grid.Restrictions.OfType<Season>()).IsEmpty();
        }
    }

    [Test]
    public async Task CandidateClues_UseARangeInsteadOfDecadesBefore2000()
    {
        var pool = RichPool();
        for (var i = 0; i < pool.Length; i += 3)
            pool[i].Year = i % 2 == 0 ? 1985 : 1995;

        var clues = GridDefinition.CandidateClues(pool, Options(0));
        var decades = clues.OfType<ReleaseDecade>().Select(d => d.Config).ToList();

        await Assert.That(decades).Contains(2000);
        await Assert.That(decades).Contains(2010);
        await Assert.That(decades.Any(d => d < ReleaseDecade.FirstGenerated)).IsFalse();
        await Assert.That(clues.OfType<ReleasedBefore>().Select(r => r.Config)).Contains(2000);
    }

    [Test]
    public async Task Generate_NeverUsesSourceTagsAsTagRestriction()
    {
        var pool = RichPool();
        for (var seed = 0; seed < 30; seed++)
        {
            var grid = GridDefinition.Generate(pool, Options(seed));
            foreach (var restriction in grid.Restrictions.OfType<Tag>())
                await Assert.That(BasedOn.SourceTags).DoesNotContain(restriction.Config.ToLowerInvariant());
        }
    }

    [Test]
    public async Task Generate_AtMostOneRestrictionPerLimitedFamily_AndTagCap()
    {
        var pool = RichPool();
        for (var seed = 0; seed < 50; seed++)
        {
            var options = Options(seed);
            options.MaxTagsPerGrid = 2;
            var grid = GridDefinition.Generate(pool, options);
            var families = grid.Restrictions.Select(r => r.RestrictionDefinition.Family).ToList();

            foreach (var family in Enum.GetValues<RestrictionFamily>().Where(f => f.IsLimitedToOnePerGrid()))
                await Assert.That(families.Count(f => f == family)).IsLessThanOrEqualTo(1);

            await Assert.That(families.Count(f => f == RestrictionFamily.Tag)).IsLessThanOrEqualTo(2);
        }
    }

    [Test]
    public async Task Generate_ExcludesRecentlyUsedRestrictions()
    {
        var pool = RichPool();
        IAnimeRestriction[] recent = [new Tag("action"), new Tag("comedy"), new ReleaseDecade(2010), new Studio("studio a")];

        for (var seed = 0; seed < 30; seed++)
        {
            var options = Options(seed);
            options.RecentlyUsed = recent;
            var grid = GridDefinition.Generate(pool, options);
            var identities = grid.Restrictions.Select(r => r.Identity).ToList();

            foreach (var r in recent)
                await Assert.That(identities).DoesNotContain(r.Identity);
        }
    }

    [Test]
    public async Task Generate_PreferredTypesDominate()
    {
        var pool = RichPool();
        var counts = new Dictionary<string, int>();
        for (var seed = 0; seed < 100; seed++)
        {
            var options = Options(seed);
            options.TypeWeights = new Dictionary<string, double> { ["Tag"] = 10, ["Studio"] = 0.1, ["Score"] = 0.1 };
            foreach (var r in GridDefinition.Generate(pool, options).Restrictions)
                counts[r.RestrictionDefinition.Name] = counts.GetValueOrDefault(r.RestrictionDefinition.Name) + 1;
        }

        await Assert.That(counts.GetValueOrDefault("Tag")).IsGreaterThan(counts.GetValueOrDefault("Studio") * 3);
        await Assert.That(counts.GetValueOrDefault("Tag")).IsGreaterThan(counts.GetValueOrDefault("Score") * 3);
    }

    [Test]
    public async Task Generate_BannedNerf_NeverPicksTheClue()
    {
        var pool = RichPool();
        for (var seed = 0; seed < 30; seed++)
        {
            var options = Options(seed);
            options.Nerfs = new Dictionary<string, double> { ["tag:ACTION"] = 1 };
            var grid = GridDefinition.Generate(pool, options);
            await Assert.That(grid.Restrictions.Select(r => r.Identity)).DoesNotContain("Tag:action");
        }
    }

    [Test]
    public async Task Generate_HalfNerf_RoughlyHalvesHowOftenTheClueShowsUp()
    {
        var pool = RichPool();

        int Count(double chance)
        {
            var count = 0;
            for (var seed = 0; seed < 300; seed++)
            {
                var options = Options(seed);
                options.Nerfs = new Dictionary<string, double> { ["Tag:action"] = chance };
                if (GridDefinition.Generate(pool, options).Restrictions.Any(r => r.Identity == "Tag:action"))
                    count++;
            }

            return count;
        }

        var normal = Count(0);
        var nerfed = Count(0.5);
        await Assert.That(normal).IsGreaterThan(30);
        await Assert.That((double)nerfed / normal).IsBetween(0.3, 0.7);
    }

    [Test]
    public async Task GenerateHardest_BannedNerf_NeverPicksTheClue()
    {
        var pool = RichPool();
        for (var seed = 0; seed < 5; seed++)
        {
            var options = Options(seed);
            options.Nerfs = new Dictionary<string, double> { ["Tag:action"] = 1 };
            var grid = GridDefinition.GenerateHardest(pool, options, new HardestGridOptions { SampleGrids = 5, Seeds = 2 },
                a => a.Top is { } top ? Math.Min(1, top / 1000.0) : 1);
            await Assert.That(grid.Restrictions.Select(r => r.Identity)).DoesNotContain("Tag:action");
        }
    }

    [Test]
    public async Task Generate_ZeroWeightDisablesType()
    {
        var pool = RichPool();
        for (var seed = 0; seed < 20; seed++)
        {
            var options = Options(seed);
            options.TypeWeights = new Dictionary<string, double> { ["Studio"] = 0 };
            var grid = GridDefinition.Generate(pool, options);
            await Assert.That(grid.Restrictions.OfType<Studio>()).IsEmpty();
        }
    }

    [Test]
    public async Task Generate_DefaultSettings_NeverPickProducer()
    {
        var pool = RichPool();
        for (var i = 0; i < pool.Length; i++)
            pool[i].Producers = [i % 2 == 0 ? "aniplex" : "kadokawa"];

        var producers = 0;
        for (var seed = 0; seed < 30; seed++)
        {
            var options = Options(seed);
            options.TypeWeights = new Dictionary<string, double>(new RestrictionOptions().TypeWeights) { ["Producer"] = 20 };
            producers += GridDefinition.Generate(pool, options).Restrictions.OfType<Producer>().Count();

            options = Options(seed);
            options.TypeWeights = new RestrictionOptions().TypeWeights;
            await Assert.That(GridDefinition.Generate(pool, options).Restrictions.OfType<Producer>()).IsEmpty();
        }

        // The pool does offer producer clues; only the default weight keeps them out.
        await Assert.That(producers).IsGreaterThan(0);
    }

    [Test]
    public async Task Generate_QualityFilter_DropsObscureTagsAndStudios()
    {
        var pool = RichPool().ToList();
        // 60 obscure anime with a tag and studio that no well-known anime has.
        for (var i = 0; i < 60; i++)
            pool.Add(Anime(tags: ["obscure tag", "action"], studios: ["tiny studio"], top: null, popularityRank: null));

        for (var seed = 0; seed < 30; seed++)
        {
            var options = Options(seed);
            options.MinWellKnownMatches = 30;
            var grid = GridDefinition.Generate(pool.ToArray(), options);

            await Assert.That(grid.Restrictions.Select(r => r.Identity)).DoesNotContain("Tag:obscure tag");
            await Assert.That(grid.Restrictions.Select(r => r.Identity)).DoesNotContain("Studio:tiny studio");
        }
    }

    [Test]
    public async Task WellKnownPool_UsesPopularityWhenLoaded_ElseTopRank()
    {
        var withPopularity = new[] { Anime(popularityRank: 1, top: 5000), Anime(popularityRank: null, top: 1) };
        await Assert.That(GridDefinition.WellKnownPool(withPopularity, new GridGenerationOptions()).Length).IsEqualTo(1);
        await Assert.That(GridDefinition.WellKnownPool(withPopularity, new GridGenerationOptions())[0].PopularityRank).IsEqualTo(1);

        var withoutPopularity = new[] { Anime(top: 10), Anime(top: 5000), Anime(top: null) };
        var pool = GridDefinition.WellKnownPool(withoutPopularity, new GridGenerationOptions { WellKnownPoolSize = 3000 });
        await Assert.That(pool.Length).IsEqualTo(1);
    }

    [Test]
    public async Task Generate_PopularOnlyWhenPopularityLoaded()
    {
        var pool = RichPool();
        foreach (var a in pool)
            a.PopularityRank = null;

        for (var seed = 0; seed < 30; seed++)
        {
            var options = Options(seed);
            options.TypeWeights = new Dictionary<string, double> { ["Popular"] = 100 };
            await Assert.That(GridDefinition.Generate(pool, options).Restrictions.OfType<Popular>()).IsEmpty();
        }
    }

    private static int CellSize(AnimeInfo[] pool, IAnimeRestriction a, IAnimeRestriction b) =>
        pool.Count(x => a.Matches(x) && b.Matches(x));

    private static IEnumerable<(IAnimeRestriction Column, IAnimeRestriction Row)> Cells(GridDefinition grid) =>
        grid.Columns.SelectMany(c => grid.Rows.Select(r => (c, r)));

    [Test]
    public async Task Generate_WeightIsPerType_SoManyTagsDontCrowdOutOtherTypes()
    {
        var pool = RichPool();
        var tags = 0;
        for (var seed = 0; seed < 100; seed++)
        {
            var options = Options(seed);
            options.MaxTagsPerGrid = 3;
            tags += GridDefinition.Generate(pool, options).Restrictions.OfType<Tag>().Count();
        }

        // Equal weights for every type: with per-candidate weights the 8 tags would fill the cap of 3 almost every time.
        await Assert.That(tags / 100.0).IsLessThan(1.5);
    }

    [Test]
    public async Task Generate_FuzzedMinimum_StaysAboveTheFloor_AndCapsLowCells()
    {
        var pool = RichPool();
        var sawLow = false;
        for (var seed = 0; seed < 60; seed++)
        {
            var options = Options(seed);
            options.MinMatchesPerCell = 40;
            options.MinMatchesFloor = 20;
            options.MinMatchesFuzzMean = 10;
            options.MaxLowCells = 1;
            var grid = GridDefinition.Generate(pool, options);

            var sizes = Cells(grid).Select(c => CellSize(pool, c.Column, c.Row)).ToList();
            await Assert.That(sizes.All(n => n >= 20)).IsTrue();
            await Assert.That(sizes.Count(n => n < 40)).IsLessThanOrEqualTo(1);
            sawLow |= sizes.Any(n => n < 40);
        }

        await Assert.That(sawLow).IsTrue();
    }

    [Test]
    public async Task DrawGridMinimum_IsMostlyNearTheTop_AndNeverBelowTheFloor()
    {
        var options = new GridGenerationOptions { MinMatchesPerCell = 50, MinMatchesFloor = 30, MinMatchesFuzzMean = 4 };
        var random = new Random(1);
        var draws = Enumerable.Range(0, 10_000).Select(_ => GridDefinition.DrawGridMinimum(options, random)).ToList();

        await Assert.That(draws.Min()).IsGreaterThanOrEqualTo(30);
        await Assert.That(draws.Max()).IsLessThanOrEqualTo(50);
        await Assert.That(draws.Count(d => d >= 46) / 10_000.0).IsGreaterThan(0.6);
        await Assert.That(draws.Count(d => d <= 40) / 10_000.0).IsLessThan(0.15);

        options.MinMatchesFuzzMean = 0;
        await Assert.That(GridDefinition.DrawGridMinimum(options, random)).IsEqualTo(50);
    }

    [Test]
    public async Task Generate_PopularKnowledgeBoost_AllowsSmallCellsOnlyForBoostedClues()
    {
        var pool = RichPool();
        var boostedUsed = 0;
        for (var seed = 0; seed < 60; seed++)
        {
            var options = Options(seed);
            options.MaxLowCells = 9;
            options.AbsoluteMinMatches = 2;
            options.TypeWeights = new Dictionary<string, double> { ["Top"] = 50 };
            options.PopularKnowledgeBoosts = new Dictionary<string, double> { ["Top:10"] = 0.2 };
            var grid = GridDefinition.Generate(pool, options);

            foreach (var (column, row) in Cells(grid))
            {
                var size = CellSize(pool, column, row);
                if (size >= 10)
                    continue;

                await Assert.That(column.Identity == "Top:10" || row.Identity == "Top:10").IsTrue();
                await Assert.That(size).IsGreaterThanOrEqualTo(2);
            }

            boostedUsed += grid.Restrictions.Count(r => r.Identity == "Top:10");
        }

        await Assert.That(boostedUsed).IsGreaterThan(0);

        // Without the boost, "Top 10" has only 10 anime and never makes 10 per cell with another clue.
        for (var seed = 0; seed < 30; seed++)
        {
            var options = Options(seed);
            options.TypeWeights = new Dictionary<string, double> { ["Top"] = 50 };
            await Assert.That(GridDefinition.Generate(pool, options).Restrictions.Select(r => r.Identity)).DoesNotContain("Top:10");
        }
    }

    [Test]
    public async Task Generate_NoBoostClue_KeepsTheNormalMinimum()
    {
        var pool = RichPool();
        foreach (var a in pool)
            a.PopularityKnown = true;

        for (var seed = 0; seed < 40; seed++)
        {
            var options = Options(seed);
            options.MaxLowCells = 9;
            options.AbsoluteMinMatches = 1;
            options.UnpopularThreshold = 300;
            options.TypeWeights = new Dictionary<string, double> { ["Unpopular"] = 50, ["Top"] = 50 };
            options.PopularKnowledgeBoosts = new Dictionary<string, double> { ["Top"] = 0.1 };
            options.NoBoost = ["Unpopular"];
            var grid = GridDefinition.Generate(pool, options);

            foreach (var (column, row) in Cells(grid).Where(c => c.Column is Unpopular || c.Row is Unpopular))
                await Assert.That(CellSize(pool, column, row)).IsGreaterThanOrEqualTo(10);
        }
    }

    [Test]
    public async Task Generate_NeverPairsRatingWithPopular_ButAllowsUnpopular()
    {
        var pool = RichPool();
        foreach (var a in pool)
            a.PopularityKnown = true;

        var sawRatingWithUnpopular = false;
        for (var seed = 0; seed < 60; seed++)
        {
            var options = Options(seed);
            options.UnpopularThreshold = 200;
            options.TypeWeights = new Dictionary<string, double> { ["Popular"] = 20, ["Unpopular"] = 20, ["Top"] = 20, ["Score"] = 20 };
            var restrictions = GridDefinition.Generate(pool, options).Restrictions.ToList();

            var rating = restrictions.Count(r => r is Top or Score);
            await Assert.That(rating).IsLessThanOrEqualTo(1);
            await Assert.That(rating > 0 && restrictions.OfType<Popular>().Any()).IsFalse();
            await Assert.That(restrictions.OfType<Popular>().Any() && restrictions.OfType<Unpopular>().Any()).IsFalse();
            sawRatingWithUnpopular |= rating > 0 && restrictions.OfType<Unpopular>().Any();
        }

        await Assert.That(sawRatingWithUnpopular).IsTrue();
    }

    [Test]
    public async Task Generate_UsesTitleClues_AtMostOnePerGrid()
    {
        var pool = RichPool();
        string[] titles = ["Naruto", "Komi-san wa", "Overlord II", "Kimetsu no Yaiba", "Bleach", "Mob Psycho 100", "Shingeki no Kyojin", "Kobayashi-san Chi"];
        for (var i = 0; i < pool.Length; i++)
            pool[i].Title = titles[i % titles.Length];

        var sawTitle = false;
        for (var seed = 0; seed < 40; seed++)
        {
            var options = Options(seed);
            options.TypeWeights = new Dictionary<string, double> { ["TitleTrait"] = 20, ["TitleStartsWith"] = 20 };
            var restrictions = GridDefinition.Generate(pool, options).Restrictions.ToList();
            var title = restrictions.Count(r => r is TitleTrait or TitleStartsWith);
            await Assert.That(title).IsLessThanOrEqualTo(1);
            sawTitle |= title == 1;
        }

        await Assert.That(sawTitle).IsTrue();
    }

    [Test]
    public async Task IsDateRelated_TrueWhenDecadeInGrid()
    {
        var grid = new GridDefinition(null, (new ReleaseDecade(2010), new Tag("x")));
        var other = new GridDefinition(null, (new Studio("y"), new Tag("x")));

        await Assert.That(grid.IsDateRelated).IsTrue();
        await Assert.That(other.IsDateRelated).IsFalse();
    }
}
