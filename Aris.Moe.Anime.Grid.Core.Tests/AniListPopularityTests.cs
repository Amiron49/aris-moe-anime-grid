using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Aris.Moe.Anime.Grid.Core.Anime;
using Aris.Moe.Anime.Grid.DataAccess.AniList;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.Core.Tests;

public class AniListPopularityTests
{
    // ---------- AniListClient ----------

    [Test]
    public async Task Client_ParsesPage_AndSendsQueryWithVariables()
    {
        string? sentBody = null;
        var handler = new TestHttpMessageHandler(async request =>
        {
            sentBody = await request.Content!.ReadAsStringAsync();
            return Json(PageJson((1, 5114, 1000), (2, null, 900)));
        });

        var client = CreateClient(handler);
        var result = await client.GetMostPopular(3, 50);

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(result.Value.Count).IsEqualTo(2);
        await Assert.That(result.Value[0]).IsEqualTo(new AniListMediaPopularity(1, 5114, 1000));
        await Assert.That(result.Value[1].MalId).IsNull();

        var body = JsonNode.Parse(sentBody!)!;
        await Assert.That(body["query"]!.GetValue<string>()).Contains("POPULARITY_DESC");
        await Assert.That(body["variables"]!["page"]!.GetValue<int>()).IsEqualTo(3);
        await Assert.That(body["variables"]!["perPage"]!.GetValue<int>()).IsEqualTo(50);
    }

    [Test]
    public async Task Client_RateLimited_ReturnsRetryAfter()
    {
        var handler = new TestHttpMessageHandler(_ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(42));
            return Task.FromResult(response);
        });

        var result = await CreateClient(handler).GetMostPopular(1, 50);

        await Assert.That(result.IsFailed).IsTrue();
        var error = result.Errors.OfType<AniListRateLimitedError>().Single();
        await Assert.That(error.RetryAfter).IsEqualTo(TimeSpan.FromSeconds(42));
    }

    [Test]
    public async Task Client_GraphQlErrors_Fail()
    {
        var handler = new TestHttpMessageHandler(_ =>
            Task.FromResult(Json("""{"data":null,"errors":[{"message":"Bad query"}]}""")));

        var result = await CreateClient(handler).GetMostPopular(1, 50);

        await Assert.That(result.IsFailed).IsTrue();
        await Assert.That(result.Errors[0].Message).Contains("Bad query");
    }

    // ---------- AniListPopularityFetcher ----------

    [Test]
    public async Task Fetcher_FetchesAllPages_AndAssignsRanksInOrder()
    {
        var requestedPages = new List<int>();
        var handler = new TestHttpMessageHandler(async request =>
        {
            var body = JsonNode.Parse(await request.Content!.ReadAsStringAsync())!;
            var page = body["variables"]!["page"]!.GetValue<int>();
            requestedPages.Add(page);
            return page == 1
                ? Json(PageJson((10, 100, 500), (11, 101, 400)))
                : Json(PageJson((12, null, 300), (13, 103, 200)));
        });

        var options = TestOptions(o => { o.TopCount = 4; o.PageSize = 2; });
        var fetcher = new AniListPopularityFetcher(CreateClient(handler, options), options, new FixedTimeProvider(Now),
            NullLogger<AniListPopularityFetcher>.Instance);

        var result = await fetcher.FetchTop();

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(requestedPages).IsEquivalentTo(new[] { 1, 2 });
        var entries = result.Value.Entries;
        await Assert.That(entries.Select(e => e.Rank)).IsEquivalentTo(new[] { 1, 2, 3, 4 });
        await Assert.That(entries.Select(e => e.AniListId)).IsEquivalentTo(new[] { 10, 11, 12, 13 });
        await Assert.That(entries[2].MalId).IsNull();
        await Assert.That(result.Value.FetchedAt).IsEqualTo(Now);
    }

    [Test]
    public async Task Fetcher_StopsOnShortPage()
    {
        var calls = 0;
        var handler = new TestHttpMessageHandler(_ =>
        {
            calls++;
            return Task.FromResult(Json(PageJson((1, 1, 10))));
        });

        var options = TestOptions(o => { o.TopCount = 500; o.PageSize = 50; });
        var fetcher = new AniListPopularityFetcher(CreateClient(handler, options), options, new FixedTimeProvider(Now),
            NullLogger<AniListPopularityFetcher>.Instance);

        var result = await fetcher.FetchTop();

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(calls).IsEqualTo(1);
        await Assert.That(result.Value.Entries.Count).IsEqualTo(1);
    }

    [Test]
    public async Task Fetcher_RetriesAfterRateLimit_ThenSucceeds()
    {
        var calls = 0;
        var handler = new TestHttpMessageHandler(_ =>
        {
            calls++;
            if (calls == 1)
            {
                var limited = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
                limited.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.Zero);
                return Task.FromResult(limited);
            }

            return Task.FromResult(Json(PageJson((1, 1, 10))));
        });

        var options = TestOptions(o => { o.TopCount = 1; o.PageSize = 1; });
        var fetcher = new AniListPopularityFetcher(CreateClient(handler, options), options, new FixedTimeProvider(Now),
            NullLogger<AniListPopularityFetcher>.Instance);

        var result = await fetcher.FetchTop();

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(calls).IsEqualTo(2);
    }

    [Test]
    public async Task Fetcher_GivesUpAfterMaxAttempts()
    {
        var calls = 0;
        var handler = new TestHttpMessageHandler(_ =>
        {
            calls++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError));
        });

        var options = TestOptions(o => { o.TopCount = 1; o.PageSize = 1; o.MaxAttemptsPerPage = 3; });
        var fetcher = new AniListPopularityFetcher(CreateClient(handler, options), options, new FixedTimeProvider(Now),
            NullLogger<AniListPopularityFetcher>.Instance);

        var result = await fetcher.FetchTop();

        await Assert.That(result.IsFailed).IsTrue();
        await Assert.That(calls).IsEqualTo(3);
    }

    // ---------- AniListPopularityStore (matching against offline DB anime) ----------

    [Test]
    public async Task Store_MatchesByMalIdFirst_ThenAniListId()
    {
        var store = new AniListPopularityStore();
        store.Replace(new AniListPopularitySnapshot(Now,
        [
            new AniListPopularityRank(1, AniListId: 10, MalId: 100, Popularity: 999),
            new AniListPopularityRank(2, AniListId: 20, MalId: null, Popularity: 888)
        ]));

        var byMal = Anime(id: 100, malId: 100, aniListId: 12345);
        var byAniList = Anime(id: 1_000_020, malId: null, aniListId: 20);
        var notListed = Anime(id: 300, malId: 300, aniListId: 30);

        await Assert.That(store.Get(byMal)).IsEqualTo(new Core.Popularity.PopularityEntry(1, 999));
        await Assert.That(store.Get(byAniList)!.Rank).IsEqualTo(2);
        await Assert.That(store.Get(notListed)).IsNull();
        await Assert.That(store.Count).IsEqualTo(2);
        await Assert.That(store.FetchedAt).IsEqualTo(Now);
    }

    [Test]
    public async Task Store_IsEmptyUntilLoaded()
    {
        var store = new AniListPopularityStore();

        await Assert.That(store.IsLoaded).IsFalse();
        await Assert.That(store.Get(Anime(1, 1, 1))).IsNull();
    }

    [Test]
    public async Task Store_MatchesAnimeFromExampleOfflineDatabase()
    {
        var repository = new DataAccess.OfflineAnimeDb.OfflineAnimeRepository(
            Options.Create(new DataAccess.OfflineAnimeDb.OfflineAnimeOptions { FilePath = "example-anime-offline-database.jsonl" }));
        var anime = await repository.GetAll();
        var nvade = anime.Single(a => a.Title == "!NVADE SHOW!");

        var store = new AniListPopularityStore();
        store.Replace(new AniListPopularitySnapshot(Now, [new AniListPopularityRank(7, AniListId: 142051, MalId: 51478, Popularity: 5)]));

        await Assert.That(store.Get(nvade)!.Rank).IsEqualTo(7);
    }

    // ---------- AniListPopularityCache ----------

    [Test]
    public async Task Cache_RoundTrips_WhenFresh()
    {
        var path = Path.Combine(Path.GetTempPath(), $"anilist-{Guid.NewGuid()}.json");
        try
        {
            var options = TestOptions(o => o.CacheFilePath = path);
            var snapshot = new AniListPopularitySnapshot(Now, [new AniListPopularityRank(1, 10, 100, 999)]);

            await new AniListPopularityCache(options, new FixedTimeProvider(Now), NullLogger<AniListPopularityCache>.Instance).Save(snapshot);
            var loaded = await new AniListPopularityCache(options, new FixedTimeProvider(Now.AddDays(6)), NullLogger<AniListPopularityCache>.Instance).TryLoad();

            await Assert.That(loaded).IsNotNull();
            await Assert.That(loaded!.FetchedAt).IsEqualTo(Now);
            await Assert.That(loaded.Entries.Single()).IsEqualTo(snapshot.Entries[0]);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public async Task Cache_IsIgnored_WhenOlderThanMaxAge()
    {
        var path = Path.Combine(Path.GetTempPath(), $"anilist-{Guid.NewGuid()}.json");
        try
        {
            var options = TestOptions(o => { o.CacheFilePath = path; o.CacheMaxAge = TimeSpan.FromDays(7); });
            var snapshot = new AniListPopularitySnapshot(Now, [new AniListPopularityRank(1, 10, 100, 999)]);

            await new AniListPopularityCache(options, new FixedTimeProvider(Now), NullLogger<AniListPopularityCache>.Instance).Save(snapshot);
            var loaded = await new AniListPopularityCache(options, new FixedTimeProvider(Now.AddDays(8)), NullLogger<AniListPopularityCache>.Instance).TryLoad();

            await Assert.That(loaded).IsNull();
        }
        finally
        {
            File.Delete(path);
        }
    }

    // ---------- AniListPopularityUpdater ----------

    [Test]
    public async Task Updater_Refresh_FillsStore_WritesCache_AndSchedulesNextRefresh()
    {
        var path = Path.Combine(Path.GetTempPath(), $"anilist-{Guid.NewGuid()}.json");
        try
        {
            var handler = new TestHttpMessageHandler(_ => Task.FromResult(Json(PageJson((10, 100, 500)))));
            var options = TestOptions(o => { o.TopCount = 1; o.PageSize = 1; o.CacheFilePath = path; o.RefreshInterval = TimeSpan.FromDays(7); });
            var time = new FixedTimeProvider(Now);
            var store = new AniListPopularityStore();
            var updater = CreateUpdater(handler, options, time, store);

            await Assert.That(updater.TimeUntilNextRefresh()).IsEqualTo(TimeSpan.Zero);

            var result = await updater.Refresh();

            await Assert.That(result.IsSuccess).IsTrue();
            await Assert.That(store.Get(Anime(100, 100, null))!.Rank).IsEqualTo(1);
            await Assert.That(File.Exists(path)).IsTrue();
            await Assert.That(updater.TimeUntilNextRefresh()).IsEqualTo(TimeSpan.FromDays(7));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public async Task Updater_FailedRefresh_KeepsOldList()
    {
        var handler = new TestHttpMessageHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)));
        var options = TestOptions(o => { o.TopCount = 1; o.PageSize = 1; o.CacheFilePath = ""; o.MaxAttemptsPerPage = 1; });
        var store = new AniListPopularityStore();
        store.Replace(new AniListPopularitySnapshot(Now, [new AniListPopularityRank(1, 10, 100, 999)]));
        var updater = CreateUpdater(handler, options, new FixedTimeProvider(Now), store);

        var result = await updater.Refresh();

        await Assert.That(result.IsFailed).IsTrue();
        await Assert.That(store.Get(Anime(100, 100, null))!.Rank).IsEqualTo(1);
    }

    [Test]
    public async Task Updater_LoadsFreshCacheOnStartup()
    {
        var path = Path.Combine(Path.GetTempPath(), $"anilist-{Guid.NewGuid()}.json");
        try
        {
            var options = TestOptions(o => o.CacheFilePath = path);
            var time = new FixedTimeProvider(Now.AddDays(1));
            await new AniListPopularityCache(options, time, NullLogger<AniListPopularityCache>.Instance)
                .Save(new AniListPopularitySnapshot(Now, [new AniListPopularityRank(1, 10, 100, 999)]));

            var store = new AniListPopularityStore();
            var updater = CreateUpdater(new TestHttpMessageHandler(_ => throw new InvalidOperationException("must not call AniList")), options, time, store);

            var loaded = await updater.TryLoadFromCache();

            await Assert.That(loaded).IsTrue();
            await Assert.That(store.IsLoaded).IsTrue();
            await Assert.That(updater.TimeUntilNextRefresh()).IsEqualTo(TimeSpan.FromDays(6));
        }
        finally
        {
            File.Delete(path);
        }
    }

    // ---------- AniListPopularityLookup ----------

    [Test]
    public async Task Lookup_ByMalId_ParsesPopularity_AndCaches()
    {
        var calls = 0;
        string? sentBody = null;
        var handler = new TestHttpMessageHandler(async request =>
        {
            calls++;
            sentBody = await request.Content!.ReadAsStringAsync();
            return Json("""{"data":{"Media":{"id":5,"popularity":1234}}}""");
        });
        var lookup = CreateLookup(handler);

        var first = await lookup.LookupPopularity(Anime(42, 42, 5));
        var second = await lookup.LookupPopularity(Anime(42, 42, 5));

        await Assert.That(first).IsEqualTo(1234);
        await Assert.That(second).IsEqualTo(1234);
        await Assert.That(calls).IsEqualTo(1);
        await Assert.That(sentBody!).Contains("idMal");
    }

    [Test]
    public async Task Lookup_AniListOnly_QueriesById()
    {
        string? sentBody = null;
        var handler = new TestHttpMessageHandler(async request =>
        {
            sentBody = await request.Content!.ReadAsStringAsync();
            return Json("""{"data":{"Media":{"id":5,"popularity":77}}}""");
        });

        var result = await CreateLookup(handler).LookupPopularity(Anime(1_000_000_005, null, 5));

        await Assert.That(result).IsEqualTo(77);
        await Assert.That(sentBody!).DoesNotContain("idMal");
        await Assert.That(JsonNode.Parse(sentBody!)!["variables"]!["id"]!.GetValue<int>()).IsEqualTo(5);
    }

    [Test]
    public async Task Lookup_NotFound_ReturnsNull()
    {
        var handler = new TestHttpMessageHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)
        {
            Content = new StringContent("""{"data":{"Media":null},"errors":[{"message":"Not Found.","status":404}]}""", Encoding.UTF8, "application/json")
        }));

        await Assert.That(await CreateLookup(handler).LookupPopularity(Anime(1, 1, 1))).IsNull();
    }

    [Test]
    public async Task Lookup_RateLimited_ReturnsNull_AndBlocksFurtherRequests()
    {
        var calls = 0;
        var handler = new TestHttpMessageHandler(_ =>
        {
            calls++;
            var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(60));
            return Task.FromResult(response);
        });
        var lookup = CreateLookup(handler, o => o.MaxLookupWait = TimeSpan.FromSeconds(1));

        var first = await lookup.LookupPopularity(Anime(1, 1, 1));
        var second = await lookup.LookupPopularity(Anime(2, 2, 2));

        await Assert.That(first).IsNull();
        await Assert.That(second).IsNull();
        await Assert.That(calls).IsEqualTo(1);
    }

    [Test]
    public async Task Lookup_AnimeInTopList_DoesNotCallAniList()
    {
        var store = new AniListPopularityStore();
        store.Replace(new AniListPopularitySnapshot(Now, [new AniListPopularityRank(1, 10, 100, 999)]));
        var handler = new TestHttpMessageHandler(_ => throw new InvalidOperationException("must not call AniList"));

        var result = await CreateLookup(handler, store: store).LookupPopularity(Anime(100, 100, 10));

        await Assert.That(result).IsEqualTo(999);
        await Assert.That(store.LowestPopularity).IsEqualTo(999);
    }

    // ---------- helpers ----------

    private static readonly DateTimeOffset Now = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);

    private static IOptionsMonitor<AniListOptions> TestOptions(Action<AniListOptions>? configure = null)
    {
        var options = new AniListOptions
        {
            Endpoint = "https://graphql.example.test",
            DelayBetweenRequests = TimeSpan.Zero,
            CacheFilePath = ""
        };
        configure?.Invoke(options);
        return new StaticOptionsMonitor<AniListOptions>(options);
    }

    private static AniListClient CreateClient(HttpMessageHandler handler, IOptionsMonitor<AniListOptions>? options = null) =>
        new(new HttpClient(handler), options ?? TestOptions());

    private static AniListPopularityLookup CreateLookup(HttpMessageHandler handler, Action<AniListOptions>? configure = null,
        AniListPopularityStore? store = null)
    {
        var options = TestOptions(configure);
        var limiter = new AniListRateLimiter(options, TimeProvider.System);
        return new AniListPopularityLookup(new AniListClient(new HttpClient(handler), options, limiter),
            store ?? new AniListPopularityStore(), options, NullLogger<AniListPopularityLookup>.Instance);
    }

    private static AniListPopularityUpdater CreateUpdater(HttpMessageHandler handler, IOptionsMonitor<AniListOptions> options,
        TimeProvider time, AniListPopularityStore store) =>
        new(new AniListPopularityFetcher(CreateClient(handler, options), options, time, NullLogger<AniListPopularityFetcher>.Instance),
            new AniListPopularityCache(options, time, NullLogger<AniListPopularityCache>.Instance),
            store, options, time, NullLogger<AniListPopularityUpdater>.Instance);

    private static HttpResponseMessage Json(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static string PageJson(params (int Id, int? IdMal, int Popularity)[] media) =>
        JsonSerializer.Serialize(new
        {
            data = new
            {
                Page = new
                {
                    media = media.Select(m => new { id = m.Id, idMal = m.IdMal, popularity = m.Popularity })
                }
            }
        });

    private static AnimeInfo Anime(int id, int? malId, int? aniListId) => new()
    {
        Id = id,
        MalId = malId,
        AniListId = aniListId,
        Title = $"Anime {id}",
        Synonyms = [],
        Year = 2020,
        Format = Format.TV,
        ImageUrl = string.Empty,
        Tags = [],
        Studios = [],
        Relations = []
    };

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class StaticOptionsMonitor<T>(T value) : IOptionsMonitor<T>
    {
        public T CurrentValue => value;
        public T Get(string? name) => value;
        public IDisposable? OnChange(Action<T, string?> listener) => null;
    }
}
