using Aris.Moe.Anime.Grid.Core.Anime;
using Aris.Moe.Anime.Grid.Core.Daily;
using Aris.Moe.Anime.Grid.DataAccess.OfflineAnimeDb;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.Core.Tests;

public class PlayablePoolTests
{
    // Winter 2027 (January to March): the previous season is fall 2026.
    private static readonly DateOnly Today = new(2027, 2, 10);

    private static AnimeInfo Anime(AiringStatus status, int year, AiringSeason season) => new()
    {
        Id = 1,
        Title = "x",
        Synonyms = [],
        Year = year,
        Format = Format.TV,
        ImageUrl = "",
        Tags = [],
        Studios = [],
        Relations = [],
        Status = status,
        Season = season
    };

    [Test]
    [Arguments(AiringStatus.Finished, 2027, AiringSeason.Winter, true)]
    [Arguments(AiringStatus.Unknown, 2027, AiringSeason.Winter, true)]
    [Arguments(AiringStatus.Upcoming, 2020, AiringSeason.Spring, false)]
    [Arguments(AiringStatus.Upcoming, 0, AiringSeason.Unknown, false)]
    [Arguments(AiringStatus.Ongoing, 2027, AiringSeason.Winter, false)]
    [Arguments(AiringStatus.Ongoing, 2026, AiringSeason.Fall, false)]
    [Arguments(AiringStatus.Ongoing, 2026, AiringSeason.Summer, true)]
    [Arguments(AiringStatus.Ongoing, 1999, AiringSeason.Fall, true)]
    [Arguments(AiringStatus.Ongoing, 2026, AiringSeason.Unknown, false)]
    [Arguments(AiringStatus.Ongoing, 2025, AiringSeason.Unknown, true)]
    [Arguments(AiringStatus.Ongoing, 0, AiringSeason.Unknown, true)]
    public async Task IsPlayable(AiringStatus status, int year, AiringSeason season, bool expected)
    {
        await Assert.That(PlayablePool.IsPlayable(Anime(status, year, season), Today)).IsEqualTo(expected);
    }

    [Test]
    public async Task SeasonIndex_ChangesAtSeasonStarts()
    {
        await Assert.That(PlayablePool.SeasonIndex(new DateOnly(2027, 3, 31)))
            .IsEqualTo(PlayablePool.SeasonIndex(new DateOnly(2027, 1, 1)));
        await Assert.That(PlayablePool.SeasonIndex(new DateOnly(2027, 4, 1)))
            .IsEqualTo(PlayablePool.SeasonIndex(new DateOnly(2027, 3, 31)) + 1);
        await Assert.That(PlayablePool.SeasonIndex(new DateOnly(2027, 1, 1)))
            .IsEqualTo(PlayablePool.SeasonIndex(new DateOnly(2026, 12, 31)) + 1);
    }

    private sealed class FixedClock : IPuzzleClock
    {
        public DateOnly Today { get; set; }
        public DateTimeOffset NextRollover => DateTimeOffset.MaxValue;
    }

    private static string Line(int id, string status, string season, int year) =>
        $$"""{"sources":["https://myanimelist.net/anime/{{id}}"],"title":"Anime {{id}}","type":"TV","episodes":12,"status":"{{status}}","animeSeason":{"season":"{{season}}","year":{{year}}},"picture":"p","synonyms":[],"studios":[],"producers":[],"relatedAnime":[],"tags":[]}""";

    [Test]
    public async Task Repository_LeavesNewAnimeOutOfThePool_ButStillKnowsThem()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".jsonl");
        await File.WriteAllLinesAsync(path, [
            """{"$schema":"test","lastUpdate":"2027-02-01"}""",
            Line(1, "FINISHED", "WINTER", 2027),
            Line(2, "UPCOMING", "SPRING", 2027),
            Line(3, "ONGOING", "WINTER", 2027),
            Line(4, "ONGOING", "FALL", 2026),
            Line(5, "ONGOING", "SPRING", 1999)
        ]);
        try
        {
            var clock = new FixedClock { Today = Today };
            var repository = new OfflineAnimeRepository(
                Options.Create(new OfflineAnimeOptions { FilePath = path, MinimumEntries = 1, MinimumRatio = 0 }),
                clock: clock);

            var pool = await repository.GetAll();
            await Assert.That(pool.Select(a => a.Id)).IsEquivalentTo([1, 5]);
            await Assert.That(pool.Single(a => a.Id == 5).Status).IsEqualTo(AiringStatus.Ongoing);
            await Assert.That(ReferenceEquals(pool, await repository.GetAll())).IsTrue();

            // Answers placed earlier still resolve.
            await Assert.That((await repository.Get(3))!.Status).IsEqualTo(AiringStatus.Ongoing);
            await Assert.That((await repository.Get(2))!.Status).IsEqualTo(AiringStatus.Upcoming);

            // Two seasons later the fall 2026 show isn't fresh any more, and the pool is a new array.
            clock.Today = new DateOnly(2027, 4, 1);
            var later = await repository.GetAll();
            await Assert.That(later.Select(a => a.Id)).IsEquivalentTo([1, 4, 5]);
            await Assert.That(ReferenceEquals(pool, later)).IsFalse();
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static string ScoredLine(int id, string status, string season, int year, double score) =>
        Line(id, status, season, year).Replace("\"tags\":[]",
            $"\"tags\":[],\"score\":{{\"arithmeticGeometricMean\":{score.ToString(System.Globalization.CultureInfo.InvariantCulture)}}}");

    [Test]
    public async Task Repository_RanksOnlyPlayableAnimeByRating()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".jsonl");
        await File.WriteAllLinesAsync(path, [
            """{"$schema":"test","lastUpdate":"2027-02-01"}""",
            ScoredLine(1, "FINISHED", "WINTER", 2020, 7.0),
            ScoredLine(2, "UPCOMING", "SPRING", 2027, 9.5),
            ScoredLine(3, "ONGOING", "FALL", 2026, 9.0),
            ScoredLine(4, "FINISHED", "WINTER", 2010, 8.0)
        ]);
        try
        {
            var clock = new FixedClock { Today = Today };
            var repository = new OfflineAnimeRepository(
                Options.Create(new OfflineAnimeOptions { FilePath = path, MinimumEntries = 1, MinimumRatio = 0 }),
                clock: clock);

            await repository.GetAll();
            await Assert.That((await repository.Get(4))!.Top).IsEqualTo(1);
            await Assert.That((await repository.Get(1))!.Top).IsEqualTo(2);
            // Unaired and brand-new shows don't take a rank while they can't be answers.
            await Assert.That((await repository.Get(2))!.Top).IsNull();
            await Assert.That((await repository.Get(3))!.Top).IsNull();

            // Once the fall 2026 show is no longer fresh, it is ranked and pushes the others down.
            clock.Today = new DateOnly(2027, 4, 1);
            await repository.GetAll();
            await Assert.That((await repository.Get(3))!.Top).IsEqualTo(1);
            await Assert.That((await repository.Get(4))!.Top).IsEqualTo(2);
            await Assert.That((await repository.Get(1))!.Top).IsEqualTo(3);
            await Assert.That((await repository.Get(2))!.Top).IsNull();
        }
        finally
        {
            File.Delete(path);
        }
    }
}
