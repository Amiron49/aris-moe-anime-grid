using System.Text.Json;
using Aris.Moe.Anime.Grid.Core;
using Aris.Moe.Anime.Grid.Core.Anime;
using Aris.Moe.Anime.Grid.Core.Popularity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.DataAccess.OfflineAnimeDb;

public class OfflineAnimeRepository : IAnimeRepository
{
    /// <summary>
    /// Anime without a MyAnimeList ID use their AniList ID shifted into this range, so the two can never collide.
    /// </summary>
    public const int AniListIdOffset = 1_000_000_000;

    private const string MalSourceMarker = "myanimelist.net/anime/";
    private const string AniListSourceMarker = "anilist.co/anime/";

    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly string _filePath;
    private readonly ILogger<OfflineAnimeRepository> _logger;
    private readonly IAnimePopularity? _popularity;
    private readonly SemaphoreSlim _loadLock = new(1, 1);
    private volatile Snapshot? _snapshot;

    public OfflineAnimeRepository(IOptions<OfflineAnimeOptions> options, ILogger<OfflineAnimeRepository>? logger = null,
        IAnimePopularity? popularity = null)
    {
        _filePath = options.Value.FilePath;
        _logger = logger ?? NullLogger<OfflineAnimeRepository>.Instance;
        _popularity = popularity;

        if (_popularity != null)
            _popularity.Changed += () =>
            {
                if (_snapshot is { } current)
                    AnnotatePopularity(current.All);
            };
    }

    /// <summary>
    /// Copies the AniList popularity rank onto the anime, so restrictions can match on it without a lookup.
    /// </summary>
    private void AnnotatePopularity(AnimeInfo[] all)
    {
        if (_popularity == null)
            return;

        foreach (var anime in all)
            anime.PopularityRank = _popularity.Rank(anime);
    }

    public bool IsLoaded => _snapshot is { All.Length: > 0 };

    public async Task<AnimeInfo[]> GetAll() => (await GetSnapshot()).All;

    public async Task<AnimeInfo?> Get(int id) => (await GetSnapshot()).ById.GetValueOrDefault(id);

    public async Task Reload(CancellationToken ct = default)
    {
        await _loadLock.WaitAsync(ct);
        try
        {
            // Build the new data completely before swapping, so readers never see a half-built cache.
            _snapshot = await Load(ct);
        }
        finally
        {
            _loadLock.Release();
        }
    }

    public Task InsertOrUpdate(AnimeInfo[] anime)
    {
        // For now, we don't support updating the JSONL file via this repository
        return Task.CompletedTask;
    }

    private async Task<Snapshot> GetSnapshot()
    {
        var snapshot = _snapshot;
        if (snapshot is { All.Length: > 0 })
            return snapshot;

        await _loadLock.WaitAsync();
        try
        {
            if (_snapshot is { All.Length: > 0 })
                return _snapshot;

            var loaded = await Load(CancellationToken.None);
            // An empty result (file missing) is not cached, so the next call tries again once the file exists.
            if (loaded.All.Length > 0)
                _snapshot = loaded;
            return loaded;
        }
        finally
        {
            _loadLock.Release();
        }
    }

    private async Task<Snapshot> Load(CancellationToken ct)
    {
        if (!File.Exists(_filePath))
        {
            _logger.LogWarning("Offline anime database file {Path} does not exist (yet).", _filePath);
            return Snapshot.Empty;
        }

        // Only what relations need is kept from each entry; the rest (thumbnails, scores, durations) can go at once,
        // which keeps the peak low while a new release loads next to the current one.
        var temp = new List<(string[] Sources, string[] RelatedAnime, AnimeInfo core)>();
        // Tags, studios and producers repeat across thousands of anime (about 640,000 strings, 11,000 different ones);
        // sharing one copy of each saves about 28 MB of memory.
        var shared = new Dictionary<string, string>(StringComparer.Ordinal);
        var skipped = 0;
        var seenIds = new HashSet<int>();

        using (var reader = new StreamReader(File.Open(_filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)))
        {
            // Skip the first line (metadata)
            await reader.ReadLineAsync(ct);

            while (await reader.ReadLineAsync(ct) is { } line)
            {
                if (string.IsNullOrWhiteSpace(line))
                    continue;

                var offlineAnime = JsonSerializer.Deserialize<OfflineAnime>(line, JsonOptions);
                if (offlineAnime == null)
                    continue;

                var core = MapToCore(offlineAnime);
                if (core == null || !seenIds.Add(core.Id))
                {
                    skipped++;
                    continue;
                }

                Share(core.Tags, shared);
                Share(core.Studios, shared);
                Share(core.Producers, shared);
                temp.Add((offlineAnime.Sources, offlineAnime.RelatedAnime, core));
            }
        }

        if (skipped > 0)
            _logger.LogInformation("Skipped {Count} offline anime entries without a usable MyAnimeList or AniList ID.", skipped);

        // Build URL to Core Map for relation resolution
        var urlToCore = new Dictionary<string, AnimeInfo>();
        foreach (var (sources, _, core) in temp)
        foreach (var source in sources)
            urlToCore[source] = core;

        // Resolve relations
        foreach (var (_, relatedAnime, core) in temp)
        {
            var relations = new List<Relation>();
            foreach (var relatedUrl in relatedAnime)
            {
                if (urlToCore.TryGetValue(relatedUrl, out var relatedCore) && relatedCore != core &&
                    relations.All(r => r.Related != relatedCore))
                {
                    relations.Add(new Relation
                    {
                        Related = relatedCore,
                        RelationType = RelationType.Other // The offline DB doesn't specify relation type
                    });
                }
            }

            core.Relations = relations.ToArray();
        }

        // Only anime with a score are ranked. Ties are broken by ID so ranks are stable between loads.
        var ranked = temp
            .Select(t => t.core)
            .Where(c => c.Score != null)
            .OrderByDescending(c => c.Score)
            .ThenBy(c => c.Id)
            .ToList();

        for (var i = 0; i < ranked.Count; i++)
            ranked[i].Top = i + 1;

        var all = temp.Select(t => t.core).ToArray();
        AnnotatePopularity(all);
        _logger.LogInformation("Loaded {Count} anime from {Path}.", all.Length, _filePath);
        return new Snapshot(all, all.ToDictionary(a => a.Id));
    }

    private static void Share(string[] values, Dictionary<string, string> shared)
    {
        for (var i = 0; i < values.Length; i++)
        {
            if (shared.TryGetValue(values[i], out var existing))
                values[i] = existing;
            else
                shared[values[i]] = values[i];
        }
    }

    internal static AnimeInfo? MapToCore(OfflineAnime offline)
    {
        var id = ExtractId(offline.Sources);
        if (id == null)
            return null;

        return new AnimeInfo
        {
            Id = id.Value,
            MalId = TryExtractSourceId(offline.Sources, MalSourceMarker),
            AniListId = TryExtractSourceId(offline.Sources, AniListSourceMarker),
            Title = offline.Title,
            Synonyms = offline.Synonyms,
            Year = offline.AnimeSeason.Year ?? 0,
            Format = MapFormat(offline.Type),
            ImageUrl = offline.Picture,
            Score = offline.Score?.ArithmeticGeometricMean ?? offline.Score?.ArithmeticMean ?? offline.Score?.Median,
            SourceCount = offline.Sources.Length,
            Tags = offline.Tags,
            Studios = offline.Studios,
            Producers = offline.Producers,
            Season = offline.AnimeSeason.Season switch
            {
                Season.WINTER => AiringSeason.Winter,
                Season.SPRING => AiringSeason.Spring,
                Season.SUMMER => AiringSeason.Summer,
                Season.FALL => AiringSeason.Fall,
                _ => AiringSeason.Unknown
            },
            Episodes = offline.Episodes,
            Relations = [] // Relations need to be resolved after all animes are loaded
        };
    }

    private static int? TryExtractSourceId(string[] sources, string marker)
    {
        var source = sources.FirstOrDefault(s => s.Contains(marker));
        return source != null && int.TryParse(source.Split('/').Last(), out var id) && id > 0 ? id : null;
    }

    /// <summary>
    /// Stable ID: the MyAnimeList ID, otherwise the AniList ID offset by <see cref="AniListIdOffset"/>.
    /// Anime with neither have no stable ID and are skipped.
    /// </summary>
    public static int? ExtractId(string[] sources)
    {
        if (TryExtractSourceId(sources, MalSourceMarker) is { } malId)
            return malId;

        if (TryExtractSourceId(sources, AniListSourceMarker) is { } aniListId && aniListId < int.MaxValue - AniListIdOffset)
            return AniListIdOffset + aniListId;

        return null;
    }

    private static Format MapFormat(AnimeType type) => type switch
    {
        AnimeType.TV => Format.TV,
        AnimeType.MOVIE => Format.Movie,
        AnimeType.OVA => Format.Ova,
        AnimeType.ONA => Format.Ona,
        AnimeType.SPECIAL => Format.Special,
        _ => Format.Unknown
    };

    private sealed record Snapshot(AnimeInfo[] All, Dictionary<int, AnimeInfo> ById)
    {
        public static readonly Snapshot Empty = new([], new Dictionary<int, AnimeInfo>());
    }
}
