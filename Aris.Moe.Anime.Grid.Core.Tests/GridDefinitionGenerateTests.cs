using Aris.Moe.Anime.Grid.Core.Anime;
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

    [Test]
    public async Task IsDateRelated_TrueWhenDecadeInGrid()
    {
        var grid = new GridDefinition(null, (new ReleaseDecade(2010), new Tag("x")));
        var other = new GridDefinition(null, (new Studio("y"), new Tag("x")));

        await Assert.That(grid.IsDateRelated).IsTrue();
        await Assert.That(other.IsDateRelated).IsFalse();
    }
}
