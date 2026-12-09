using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Aris.Moe.Anime.Grid.Tests;

/// <summary>
/// The whole app with SQLite in memory, a generated anime file, and no calls to AniList or GitHub.
/// </summary>
public class TestApp : WebApplicationFactory<Program>
{
    public const string AdminKey = "test-admin-key";

    private readonly string _animeFile = Path.Combine(Path.GetTempPath(), $"anime-grid-test-{Guid.NewGuid()}.jsonl");
    private readonly string? _adminKey;
    private readonly IReadOnlyDictionary<string, string> _settings;
    private readonly Action<IServiceCollection>? _services;

    public TestApp(string? adminKey = AdminKey, IReadOnlyDictionary<string, string>? settings = null,
        Action<IServiceCollection>? services = null)
    {
        _adminKey = adminKey;
        _settings = settings ?? new Dictionary<string, string>();
        _services = services;
        WriteAnimeFile(_animeFile);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        // UseSetting is visible while Program.cs builds the app; ConfigureAppConfiguration would be applied too late.
        builder.UseSetting("Database:UseSqliteInMemory", "true");
        builder.UseSetting("OfflineAnime:FilePath", _animeFile);
        builder.UseSetting("OfflineAnime:AutoUpdate", "false");
        builder.UseSetting("AniList:Enabled", "false");
        builder.UseSetting("AniList:CacheFilePath", "");
        builder.UseSetting("Admin:ApiKey", _adminKey ?? "");
        builder.UseSetting("DailyPuzzle:MinMatchesPerCell", "5");
        builder.UseSetting("DailyPuzzle:MaxMatchesPerCell", "600");
        builder.UseSetting("DailyPuzzle:ScheduleDaysAhead", "2");
        builder.UseSetting("Restrictions:MinWellKnownMatches", "0");
        // Every test title is "Test Anime N", so title clues would match all 600 anime and leave no wrong answer in a cell.
        builder.UseSetting("Restrictions:TypeWeights:TitleTrait", "0");
        builder.UseSetting("Restrictions:TypeWeights:TitleStartsWith", "0");
        // Tests send many requests from one client; RateLimitingTests turn this back on.
        builder.UseSetting("RateLimiting:Enabled", "false");
        builder.UseSetting("Rendering:CoverCacheDirectory", Path.Combine(Path.GetTempPath(), "anime-grid-test-covers"));
        foreach (var (key, value) in _settings)
            builder.UseSetting(key, value);
        if (_services != null)
            builder.ConfigureTestServices(_services);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        try { File.Delete(_animeFile); } catch (IOException) { }
    }

    /// <summary>
    /// 600 anime with enough overlap that any generated grid is solvable.
    /// </summary>
    private static void WriteAnimeFile(string path)
    {
        string[] tags = ["action", "comedy", "drama", "fantasy", "romance", "school", "magic", "isekai", "mecha", "sports"];
        var lines = new List<string> { """{"$schema":"test","lastUpdate":"2026-12-01"}""" };
        for (var i = 1; i <= 600; i++)
        {
            lines.Add(JsonSerializer.Serialize(new
            {
                sources = new[] { $"https://myanimelist.net/anime/{i}", $"https://anilist.co/anime/{i}" },
                title = $"Test Anime {i}",
                type = i % 3 == 0 ? "MOVIE" : "TV",
                episodes = 12,
                status = "FINISHED",
                animeSeason = new { season = "SPRING", year = 1990 + i % 30 },
                picture = $"https://example.test/{i}.jpg",
                thumbnail = $"https://example.test/{i}t.jpg",
                synonyms = new[] { $"Synonym {i}" },
                studios = new[] { i % 4 == 0 ? "studio a" : "studio b" },
                producers = Array.Empty<string>(),
                relatedAnime = Array.Empty<string>(),
                tags = new[] { tags[i % 10], tags[(i + 3) % 10], tags[(i + 6) % 10], i % 2 == 0 ? "based on a manga" : "original work" },
                score = new { arithmeticGeometricMean = 5.0 + i % 5, arithmeticMean = 5.0 + i % 5, median = 5.0 + i % 5 }
            }));
        }

        // Not aired yet, so never part of a grid or the search.
        lines.Add(JsonSerializer.Serialize(new
        {
            sources = new[] { $"https://myanimelist.net/anime/{UpcomingAnimeId}" },
            title = "Brand New Upcoming Show",
            type = "TV",
            episodes = 0,
            status = "UPCOMING",
            animeSeason = new { season = "SPRING", year = 2099 },
            picture = "https://example.test/new.jpg",
            synonyms = Array.Empty<string>(),
            studios = new[] { "studio a" },
            producers = Array.Empty<string>(),
            relatedAnime = Array.Empty<string>(),
            tags = tags
        }));

        File.WriteAllLines(path, lines);
    }

    public const int UpcomingAnimeId = 601;
}
