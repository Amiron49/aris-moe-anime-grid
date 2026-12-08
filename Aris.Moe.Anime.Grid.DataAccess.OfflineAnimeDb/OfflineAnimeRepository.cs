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

        // The file is read in chunks and each line parsed straight from its bytes: no string per line, no intermediate
        // objects, and of the URLs only hashes are kept. A new release loads next to the one in use, so this is where
        // the weekly update peaks.
        var state = new LoadState();
        await using (var stream = new FileStream(_filePath, FileMode.Open, FileAccess.Read,
                         FileShare.ReadWrite | FileShare.Delete, bufferSize: 0, FileOptions.Asynchronous | FileOptions.SequentialScan))
        {
            var buffer = new byte[64 * 1024];
            int start = 0, end = 0;
            var eof = false;
            var metadataSkipped = false;

            while (true)
            {
                var newline = Array.IndexOf(buffer, (byte)'\n', start, end - start);
                if (newline < 0 && !eof)
                {
                    // Move the unfinished line to the front, grow the buffer if one line fills it, and read more.
                    if (start > 0)
                    {
                        Buffer.BlockCopy(buffer, start, buffer, 0, end - start);
                        end -= start;
                        start = 0;
                    }

                    if (end == buffer.Length)
                        Array.Resize(ref buffer, buffer.Length * 2);

                    var read = await stream.ReadAsync(buffer.AsMemory(end), ct);
                    if (read == 0)
                        eof = true;
                    end += read;
                    continue;
                }

                var lineEnd = newline < 0 ? end : newline;
                if (!metadataSkipped)
                    metadataSkipped = true; // The first line is the metadata object.
                else
                    state.Add(buffer.AsSpan(start, lineEnd - start));

                if (newline < 0)
                    break;
                start = newline + 1;
            }
        }

        if (state.Skipped > 0)
            _logger.LogInformation("Skipped {Count} offline anime entries without a usable MyAnimeList or AniList ID.", state.Skipped);
        if (state.Broken > 0)
            _logger.LogWarning("Skipped {Count} offline anime entries that could not be read.", state.Broken);

        var all = state.Build();
        AnnotatePopularity(all);
        _logger.LogInformation("Loaded {Count} anime from {Path}.", all.Length, _filePath);
        return new Snapshot(all, all.ToDictionary(a => a.Id));
    }

    /// <summary>
    /// The entries read so far, and what is needed to link them once all are read. <see cref="Build"/> lets go of the
    /// parser and its URL hashes as soon as relations are resolved.
    /// </summary>
    private sealed class LoadState
    {
        private OfflineAnimeLineParser? _parser = new();
        private readonly List<(AnimeInfo Anime, int SourceEnd, int RelatedEnd)> _entries = [];
        private readonly HashSet<int> _seenIds = [];

        public int Skipped { get; private set; }
        public int Broken { get; private set; }

        public void Add(ReadOnlySpan<byte> line)
        {
            line = line.Trim(" \t\r"u8);
            if (line.IsEmpty)
                return;

            var parser = _parser!;
            int sources = parser.SourceKeys.Count, related = parser.RelatedKeys.Count;
            AnimeInfo? anime;
            try
            {
                anime = parser.Parse(line);
            }
            catch (JsonException)
            {
                parser.Rollback(sources, related);
                Broken++;
                return;
            }

            if (anime == null || !_seenIds.Add(anime.Id))
            {
                parser.Rollback(sources, related);
                Skipped++;
                return;
            }

            _entries.Add((anime, parser.SourceKeys.Count, parser.RelatedKeys.Count));
        }

        public AnimeInfo[] Build()
        {
            var all = new AnimeInfo[_entries.Count];
            for (var i = 0; i < all.Length; i++)
                all[i] = _entries[i].Anime;

            ResolveRelations();
            _parser = null;
            _entries.Clear();
            _entries.Capacity = 0;

            // Only anime with a score are ranked. Ties are broken by ID so ranks are stable between loads.
            var ranked = all
                .Where(c => c.Score != null)
                .OrderByDescending(c => c.Score)
                .ThenBy(c => c.Id)
                .ToList();

            for (var i = 0; i < ranked.Count; i++)
                ranked[i].Top = i + 1;

            return all;
        }

        private void ResolveRelations()
        {
            var sourceKeys = _parser!.SourceKeys;
            var relatedKeys = _parser.RelatedKeys;

            var urlToCore = new Dictionary<long, AnimeInfo>(sourceKeys.Count);
            int sourceStart = 0;
            foreach (var (anime, sourceEnd, _) in _entries)
            {
                for (var i = sourceStart; i < sourceEnd; i++)
                    urlToCore[sourceKeys[i]] = anime;
                sourceStart = sourceEnd;
            }

            var relations = new List<Relation>();
            var relatedStart = 0;
            foreach (var (core, _, relatedEnd) in _entries)
            {
                relations.Clear();
                for (var i = relatedStart; i < relatedEnd; i++)
                {
                    if (urlToCore.TryGetValue(relatedKeys[i], out var relatedCore) && relatedCore != core &&
                        relations.All(r => r.Related != relatedCore))
                    {
                        relations.Add(new Relation
                        {
                            Related = relatedCore,
                            RelationType = RelationType.Other // The offline DB doesn't specify relation type
                        });
                    }
                }

                relatedStart = relatedEnd;
                core.Relations = relations.Count == 0 ? [] : relations.ToArray();
            }
        }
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

    private sealed record Snapshot(AnimeInfo[] All, Dictionary<int, AnimeInfo> ById)
    {
        public static readonly Snapshot Empty = new([], new Dictionary<int, AnimeInfo>());
    }
}
