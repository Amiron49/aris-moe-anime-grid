using System.Text.Json;
using Aris.Moe.Anime.Grid.Core;
using FluentResults;
using Aris.Moe.Anime.Grid.Core.Anime;
using Aris.Moe.Anime.Grid.Core.Daily;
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
    private readonly OfflineAnimeOptions _options;
    private readonly ILogger<OfflineAnimeRepository> _logger;
    private readonly IAnimePopularity? _popularity;
    private readonly SemaphoreSlim _loadLock = new(1, 1);
    private readonly IPuzzleClock? _clock;
    private volatile Snapshot? _snapshot;
    private volatile Pool? _pool;

    public OfflineAnimeRepository(IOptions<OfflineAnimeOptions> options, ILogger<OfflineAnimeRepository>? logger = null,
        IAnimePopularity? popularity = null, IPuzzleClock? clock = null)
    {
        _clock = clock;
        _options = options.Value;
        _filePath = _options.FilePath;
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

        var known = _popularity.IsLoaded;
        foreach (var anime in all)
        {
            anime.PopularityRank = _popularity.Rank(anime);
            anime.PopularityKnown = known;
        }
    }

    public bool IsLoaded => _snapshot is { All.Length: > 0 };

    /// <summary>
    /// The playable anime (see <see cref="PlayablePool"/>). The array is the same until the data or the season changes,
    /// so the search index and other caches keyed on it are rebuilt exactly then.
    /// </summary>
    public async Task<AnimeInfo[]> GetAll()
    {
        var snapshot = await GetSnapshot();
        var today = _clock?.Today ?? DateOnly.FromDateTime(DateTime.UtcNow);
        var season = PlayablePool.SeasonIndex(today);
        var pool = _pool;
        if (pool != null && ReferenceEquals(pool.Snapshot, snapshot) && pool.Season == season)
            return pool.Anime;

        pool = new Pool(snapshot, season, snapshot.All.Where(a => PlayablePool.IsPlayable(a, today)).ToArray());
        // "Top N rated" ranks only playable anime, so every rank in it can actually be an answer.
        PlayablePool.AssignRatingRanks(snapshot.All, pool.Anime);
        _pool = pool;
        return pool.Anime;
    }

    /// <summary>
    /// Any known anime, playable or not, so answers placed before an anime left the pool keep showing.
    /// </summary>

    public async Task<AnimeInfo?> Get(int id) => (await GetSnapshot()).ById.GetValueOrDefault(id);

    public async Task<AnimeInfo[]> GetEverything() => (await GetSnapshot()).All;

    /// <summary>The last file that passed the checks, kept when a new release replaces it.</summary>
    public static string BackupFilePath(string filePath) => filePath + ".bak";

    /// <summary>
    /// Reads the file again and swaps it in, but only if it passes the same checks as a new release; otherwise the data
    /// in use stays.
    /// </summary>
    public async Task Reload(CancellationToken ct = default)
    {
        await _loadLock.WaitAsync(ct);
        try
        {
            // Build the new data completely before swapping, so readers never see a half-built cache.
            var loaded = await Load(_filePath, ct);
            var check = Check(loaded, _snapshot?.All.Length ?? 0);
            if (check.IsFailed)
            {
                _logger.LogWarning("Not reloading {Path}, keeping the data in use: {Errors}", _filePath, Messages(check));
                return;
            }

            _snapshot = loaded.Snapshot;
        }
        finally
        {
            _loadLock.Release();
        }
    }

    /// <summary>
    /// Loads <paramref name="candidatePath"/> (a new release) and, only if it passes every check, makes it the live file,
    /// keeps the previous live file as <see cref="BackupFilePath"/> and swaps the new data in. On failure nothing changes:
    /// not the files, not the data in use. The candidate is parsed once; the data built for the check is the data used.
    /// </summary>
    public async Task<Result> Install(string candidatePath, CancellationToken ct = default)
    {
        await _loadLock.WaitAsync(ct);
        try
        {
            var loaded = await Load(candidatePath, ct);
            var check = Check(loaded, _snapshot?.All.Length ?? 0);
            if (check.IsFailed)
                return check;

            var directory = Path.GetDirectoryName(Path.GetFullPath(_filePath));
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            if (File.Exists(_filePath))
                File.Replace(candidatePath, _filePath, BackupFilePath(_filePath), ignoreMetadataErrors: true);
            else
                File.Move(candidatePath, _filePath);

            _snapshot = loaded.Snapshot;
            return Result.Ok();
        }
        finally
        {
            _loadLock.Release();
        }
    }

    /// <summary>
    /// Whether loaded data is fit to replace the data in use: the metadata line is there, no line is broken, there are at
    /// least <see cref="OfflineAnimeOptions.MinimumEntries"/> anime, and not fewer than
    /// <see cref="OfflineAnimeOptions.MinimumRatio"/> of the <paramref name="currentCount"/> in use.
    /// </summary>
    private Result Check(LoadResult loaded, int currentCount)
    {
        if (loaded.Error != null)
            return Result.Fail(loaded.Error);

        if (loaded.Broken > 0)
            return Result.Fail($"{loaded.Broken} entries could not be read.");

        var count = loaded.Snapshot.All.Length;
        if (count < _options.MinimumEntries)
            return Result.Fail($"Only {count} anime could be read, expected at least {_options.MinimumEntries}.");

        if (currentCount > 0 && count < currentCount * _options.MinimumRatio)
            return Result.Fail($"Only {count} anime could be read, down from {currentCount} in use " +
                               $"(the minimum is {_options.MinimumRatio:P0}).");

        return Result.Ok();
    }

    private static string Messages(ResultBase result) => string.Join("; ", result.Errors.Select(e => e.Message));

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

            var loaded = await LoadAtStartup();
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

    /// <summary>
    /// The first load. If the live file fails the checks (cut short by a crash, edited by hand) and the last good copy
    /// passes them, that copy is restored and used, and the release tag is deleted so the updater downloads again. If
    /// neither passes, whichever has anime is used anyway: some data beats none.
    /// </summary>
    private async Task<Snapshot> LoadAtStartup()
    {
        LoadResult? main = await Load(_filePath, CancellationToken.None);
        var check = Check(main, 0);
        if (check.IsSuccess)
            return main.Snapshot;

        var backupPath = BackupFilePath(_filePath);
        if (main.Error is not MissingFile)
            _logger.LogWarning("Offline anime database file {Path} failed its checks: {Errors}", _filePath, Messages(check));

        if (!File.Exists(backupPath))
            return main.Snapshot;

        var mainCount = main.Snapshot.All.Length;
        main = null; // Let it go before loading the backup next to it.

        LoadResult? backup = await Load(backupPath, CancellationToken.None);
        var backupCheck = Check(backup, 0);
        if (backupCheck.IsSuccess)
        {
            _logger.LogWarning("Using the last good copy {Path} instead.", backupPath);
            try
            {
                File.Copy(backupPath, _filePath, overwrite: true);
                var tagPath = OfflineAnimeDatabaseUpdater.TagFilePath(_filePath);
                if (File.Exists(tagPath))
                    File.Delete(tagPath);
            }
            catch (IOException ex)
            {
                _logger.LogWarning(ex, "Could not restore {Path} from {Backup}.", _filePath, backupPath);
            }

            return backup.Snapshot;
        }

        _logger.LogWarning("The last good copy {Path} failed its checks too: {Errors}", backupPath, Messages(backupCheck));
        if (mainCount == 0 && backup.Snapshot.All.Length > 0)
            return backup.Snapshot;

        backup = null; // As above.
        return mainCount > 0 ? (await Load(_filePath, CancellationToken.None)).Snapshot : Snapshot.Empty;
    }

    private sealed class MissingFile(string path) : Error($"The file {path} does not exist.");

    private sealed record LoadResult(Snapshot Snapshot, IError? Error, int Broken);

    private async Task<LoadResult> Load(string path, CancellationToken ct)
    {
        if (!File.Exists(path))
        {
            _logger.LogWarning("Offline anime database file {Path} does not exist (yet).", path);
            return new LoadResult(Snapshot.Empty, new MissingFile(path), 0);
        }

        // The file is read in chunks and each line parsed straight from its bytes: no string per line, no intermediate
        // objects, and of the URLs only hashes are kept. A new release loads next to the one in use, so this is where
        // the weekly update peaks.
        var state = new LoadState();
        IError? error = null;
        await using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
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
                {
                    metadataSkipped = true; // The first line is the metadata object.
                    error = CheckMetadata(buffer.AsSpan(start, lineEnd - start));
                }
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
        _logger.LogInformation("Loaded {Count} anime from {Path}.", all.Length, path);
        return new LoadResult(new Snapshot(all, all.ToDictionary(a => a.Id)), error, state.Broken);
    }

    /// <summary>The first line must be a JSON object, and not an anime (those have sources).</summary>
    private static IError? CheckMetadata(ReadOnlySpan<byte> line)
    {
        line = line.Trim(" \t\r"u8);
        if (line.IsEmpty)
            return new Error("The file is empty.");

        try
        {
            var reader = new Utf8JsonReader(line, isFinalBlock: true, state: default);
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
                return new Error("The first line is not the metadata object.");

            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                if (reader.ValueTextEquals("sources"u8))
                    return new Error("The first line is not the metadata object.");
                reader.Read();
                reader.Skip();
            }

            return reader.TokenType == JsonTokenType.EndObject && !reader.Read()
                ? null
                : new Error("The first line is not valid JSON.");
        }
        catch (JsonException)
        {
            return new Error("The first line is not valid JSON.");
        }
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

            // A first ranking without unaired anime. GetAll ranks again among the playable anime of the current season.
            PlayablePool.AssignRatingRanks(all, all.Where(a => a.Status != AiringStatus.Upcoming));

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

    private sealed record Pool(Snapshot Snapshot, int Season, AnimeInfo[] Anime);

    private sealed record Snapshot(AnimeInfo[] All, Dictionary<int, AnimeInfo> ById)
    {
        public static readonly Snapshot Empty = new([], new Dictionary<int, AnimeInfo>());
    }
}
