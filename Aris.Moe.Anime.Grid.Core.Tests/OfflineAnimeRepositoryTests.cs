using Aris.Moe.Anime.Grid.Core.Anime;
using Aris.Moe.Anime.Grid.DataAccess.OfflineAnimeDb;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.Core.Tests;

public class OfflineAnimeRepositoryTests
{
    private static OfflineAnimeRepository CreateRepository(string path = "example-anime-offline-database.jsonl") =>
        new(Options.Create(new OfflineAnimeOptions { FilePath = path }));

    [Test]
    public async Task GetAll_WorksWithExampleFile()
    {
        var repository = CreateRepository();

        var animes = await repository.GetAll();

        await Assert.That(animes).IsNotEmpty();
        await Assert.That(repository.IsLoaded).IsTrue();
        // Check first anime: !NVADE SHOW!
        var first = animes.FirstOrDefault(a => a.Title == "!NVADE SHOW!");
        await Assert.That(first).IsNotNull();
        await Assert.That(first!.Id).IsEqualTo(51478); // MAL ID
        await Assert.That(first.MalId).IsEqualTo(51478);
        await Assert.That(first.AniListId).IsEqualTo(142051);
        await Assert.That(first.Year).IsEqualTo(2020);
        await Assert.That(first.Format).IsEqualTo(Anime.Format.Special);
        await Assert.That(first.Studios).Contains("sanzigen");
        await Assert.That(first.SourceCount).IsEqualTo(4);
        // arithmeticGeometricMean is preferred over arithmeticMean and median
        await Assert.That(first.Score).IsEqualTo(6.166530180158627);
        await Assert.That(await repository.Get(51478)).IsEqualTo(first);
    }

    [Test]
    public async Task GetAll_ResolvesRelations()
    {
        var repository = CreateRepository();

        var animes = await repository.GetAll();

        var bangDream = animes.FirstOrDefault(a => a.Id == 37869);
        if (bangDream != null)
        {
            var nvadeShow = animes.First(a => a.Id == 51478);
            await Assert.That(nvadeShow.Relations).Any(r => r.Related.Id == 37869);
        }
    }

    [Test]
    public async Task GetAll_MapsTagsForBasedOnRestriction()
    {
        var animes = await CreateRepository().GetAll();

        var eiji = animes.FirstOrDefault(a => a.Title == "\"Eiji\"");
        await Assert.That(eiji!.Tags).Contains("based on a manga");

        var eiyuu = animes.FirstOrDefault(a => a.Title == "\"Eiyuu\" Kaitai");
        await Assert.That(eiyuu!.Tags).Contains("based on a light novel");
    }

    [Test]
    public async Task GetAll_RanksOnlyScoredAnime()
    {
        var animes = await CreateRepository().GetAll();

        var ranked = animes.Where(a => a.Score != null).OrderByDescending(a => a.Score).ThenBy(a => a.Id).ToList();

        for (var i = 0; i < ranked.Count; i++)
            await Assert.That(ranked[i].Top).IsEqualTo(i + 1);

        foreach (var unscored in animes.Where(a => a.Score == null))
            await Assert.That(unscored.Top).IsNull();
    }

    [Test]
    public async Task GetAll_SameFileTwice_GivesSameIds()
    {
        var first = (await CreateRepository().GetAll()).Select(a => a.Id).ToArray();
        var second = (await CreateRepository().GetAll()).Select(a => a.Id).ToArray();

        await Assert.That(second).IsEquivalentTo(first);
    }

    [Test]
    public async Task ExtractId_PrefersMal_ThenOffsetAniList_ElseNull()
    {
        await Assert.That(OfflineAnimeRepository.ExtractId(["https://anilist.co/anime/5", "https://myanimelist.net/anime/5"]))
            .IsEqualTo(5);
        await Assert.That(OfflineAnimeRepository.ExtractId(["https://anilist.co/anime/5", "https://kitsu.app/anime/1"]))
            .IsEqualTo(OfflineAnimeRepository.AniListIdOffset + 5);
        await Assert.That(OfflineAnimeRepository.ExtractId(["https://kitsu.app/anime/1", "https://anidb.net/anime/2"]))
            .IsNull();
    }

    [Test]
    public async Task GetAll_SkipsEntriesWithoutMalOrAniListId()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".jsonl");
        const string entry = """{"sources":[SOURCES],"title":"T","type":"TV","episodes":12,"status":"FINISHED","animeSeason":{"season":"FALL","year":2020},"picture":"","thumbnail":"","synonyms":[],"studios":[],"producers":["aniplex"],"relatedAnime":[],"tags":[]}""";
        await File.WriteAllLinesAsync(path, [
            "{}",
            entry.Replace("SOURCES", "\"https://myanimelist.net/anime/7\""),
            entry.Replace("SOURCES", "\"https://anilist.co/anime/7\""),
            entry.Replace("SOURCES", "\"https://kitsu.app/anime/7\"")
        ]);

        try
        {
            var animes = await CreateRepository(path).GetAll();

            await Assert.That(animes.Select(a => a.Id)).IsEquivalentTo([7, OfflineAnimeRepository.AniListIdOffset + 7]);
            await Assert.That(animes[0].Season).IsEqualTo(AiringSeason.Fall);
            await Assert.That(animes[0].Episodes).IsEqualTo(12);
            await Assert.That(animes[0].Producers).IsEquivalentTo(["aniplex"]);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public async Task GetAll_ReadsEscapedText_SkipsBrokenLines_AndToleratesCrLf()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".jsonl");
        // Escaped slashes in a related URL must still match the unescaped source; unknown fields are ignored.
        const string first = """{"sources":["https://myanimelist.net/anime/1"],"title":"Café \"One\"","type":"MOVIE","episodes":1,"status":"FINISHED","animeSeason":{"season":"SPRING","year":null},"picture":"p1","thumbnail":"t1","score":null,"synonyms":["Uno"],"studios":["studio a"],"producers":[],"relatedAnime":["https:\/\/myanimelist.net\/anime\/2"],"tags":["drama"],"somethingNew":{"nested":[1,2,3]}}""";
        const string second = """{"sources":["https://myanimelist.net/anime/2"],"title":"Two","type":"ONA","episodes":3,"status":"FINISHED","animeSeason":{"season":"UNDEFINED"},"picture":"p2","thumbnail":"t2","score":{"arithmeticMean":7.5,"median":7.0},"synonyms":[],"studios":["studio a"],"producers":[],"relatedAnime":["https://myanimelist.net/anime/1","https://myanimelist.net/anime/1"],"tags":["drama"]}""";
        await File.WriteAllTextAsync(path, string.Join("\r\n", "{}", first, "{\"sources\":[\"https://myanimelist.net/anime/3\"", "", second) + "\r\n");

        try
        {
            var animes = await CreateRepository(path).GetAll();

            await Assert.That(animes.Select(a => a.Id)).IsEquivalentTo([1, 2]);
            var one = animes[0];
            var two = animes[1];
            await Assert.That(one.Title).IsEqualTo("Café \"One\"");
            await Assert.That(one.Format).IsEqualTo(Anime.Format.Movie);
            await Assert.That(one.Year).IsEqualTo(0);
            await Assert.That(one.Season).IsEqualTo(AiringSeason.Spring);
            await Assert.That(one.Score).IsNull();
            await Assert.That(one.Synonyms).IsEquivalentTo(["Uno"]);
            await Assert.That(one.Relations.Select(r => r.Related)).IsEquivalentTo([two]);
            await Assert.That(two.Relations.Select(r => r.Related)).IsEquivalentTo([one]);
            await Assert.That(two.Score).IsEqualTo(7.5);
            await Assert.That(two.Top).IsEqualTo(1);
            await Assert.That(two.Season).IsEqualTo(AiringSeason.Unknown);
            // Repeated tags and studios are one shared string.
            await Assert.That(ReferenceEquals(one.Studios[0], two.Studios[0])).IsTrue();
            await Assert.That(ReferenceEquals(one.Tags[0], two.Tags[0])).IsTrue();
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public async Task Reload_SwapsInNewData()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".jsonl");
        File.Copy("example-anime-offline-database.jsonl", path);
        try
        {
            // Checks that would refuse a two-entry file are off here; they have their own tests.
            var repository = new OfflineAnimeRepository(Options.Create(
                new OfflineAnimeOptions { FilePath = path, MinimumEntries = 1, MinimumRatio = 0 }));
            var before = await repository.GetAll();

            var lines = await File.ReadAllLinesAsync(path);
            await File.WriteAllLinesAsync(path, lines.Take(3));
            await repository.Reload();
            var after = await repository.GetAll();

            await Assert.That(after.Length).IsEqualTo(2);
            await Assert.That(before.Length).IsGreaterThan(2);
            await Assert.That(ReferenceEquals(before, after)).IsFalse();
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public async Task GetAll_MissingFile_ReturnsEmpty_AndIsNotLoaded()
    {
        var repository = CreateRepository("does-not-exist.jsonl");

        await Assert.That(await repository.GetAll()).IsEmpty();
        await Assert.That(repository.IsLoaded).IsFalse();
    }
}
