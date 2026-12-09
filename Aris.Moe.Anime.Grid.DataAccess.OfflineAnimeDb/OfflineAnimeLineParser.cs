using System.Globalization;
using System.Text.Json;
using Aris.Moe.Anime.Grid.Core.Anime;

namespace Aris.Moe.Anime.Grid.DataAccess.OfflineAnimeDb;

/// <summary>
/// Reads one line of the anime-offline-database straight from its UTF-8 bytes into an <see cref="AnimeInfo"/>, without
/// a string of the line or an <see cref="OfflineAnime"/> in between. Fields the app doesn't use (thumbnail, duration)
/// are skipped unread.
/// </summary>
/// <remarks>
/// Source and related-anime URLs are only needed to match relations, so they are kept as 64-bit hashes in
/// <see cref="SourceKeys"/> and <see cref="RelatedKeys"/> instead of as strings: about 200,000 URLs of 30 to 80
/// characters each. Two different URLs share a hash with a chance of about one in a billion per release, and the worst
/// that could do is add one wrong relation.
/// </remarks>
internal sealed class OfflineAnimeLineParser
{
    private static ReadOnlySpan<byte> MalMarker => "myanimelist.net/anime/"u8;
    private static ReadOnlySpan<byte> AniListMarker => "anilist.co/anime/"u8;

    // Tags, studios and producers repeat across thousands of anime (about 640,000 strings, 11,000 different ones);
    // sharing one copy of each saves about 28 MB, and looking them up by span means a repeat allocates nothing.
    private readonly HashSet<string> _shared = new(StringComparer.Ordinal);
    private readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> _sharedLookup;
    private readonly List<string> _strings = [];
    private char[] _chars = new char[256];
    private byte[] _bytes = new byte[256];

    public OfflineAnimeLineParser() => _sharedLookup = _shared.GetAlternateLookup<ReadOnlySpan<char>>();

    /// <summary>Hashes of every parsed entry's source URLs, in order.</summary>
    public List<long> SourceKeys { get; } = [];

    /// <summary>Hashes of every parsed entry's related-anime URLs, in order.</summary>
    public List<long> RelatedKeys { get; } = [];

    /// <summary>
    /// Parses one entry. Its URL hashes are appended to <see cref="SourceKeys"/> and <see cref="RelatedKeys"/>; call
    /// <see cref="Rollback"/> to drop them again if the entry is not used. Returns null for an entry without a MyAnimeList
    /// or AniList ID. Throws <see cref="JsonException"/> for a broken line.
    /// </summary>
    public AnimeInfo? Parse(ReadOnlySpan<byte> line)
    {
        var reader = new Utf8JsonReader(line, isFinalBlock: true, state: default);
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
            throw new JsonException("An entry is not a JSON object.");

        var sourceCount = 0;
        int? malId = null, aniListId = null;
        bool malSeen = false, aniListSeen = false;
        string? title = null, picture = null;
        string[] synonyms = [], studios = [], producers = [], tags = [];
        var format = Format.Unknown;
        var season = AiringSeason.Unknown;
        var status = AiringStatus.Unknown;
        int episodes = 0, year = 0;
        double? score = null;

        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            if (reader.ValueTextEquals("sources"u8))
            {
                ReadArray(ref reader);
                while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
                {
                    var url = Unescaped(ref reader);
                    SourceKeys.Add(Hash(url));
                    sourceCount++;
                    // Like the first source that contains the marker, as before: its last path segment is the ID.
                    if (!malSeen && url.IndexOf(MalMarker) >= 0)
                    {
                        malSeen = true;
                        malId = LastSegmentId(url);
                    }
                    else if (!aniListSeen && url.IndexOf(AniListMarker) >= 0)
                    {
                        aniListSeen = true;
                        aniListId = LastSegmentId(url);
                    }
                }
            }
            else if (reader.ValueTextEquals("relatedAnime"u8))
            {
                ReadArray(ref reader);
                while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
                    RelatedKeys.Add(Hash(Unescaped(ref reader)));
            }
            else if (reader.ValueTextEquals("title"u8))
            {
                reader.Read();
                title = reader.GetString();
            }
            else if (reader.ValueTextEquals("picture"u8))
            {
                reader.Read();
                picture = reader.GetString();
            }
            else if (reader.ValueTextEquals("type"u8))
            {
                reader.Read();
                format = ReadFormat(ref reader);
            }
            else if (reader.ValueTextEquals("episodes"u8))
            {
                reader.Read();
                episodes = reader.TokenType == JsonTokenType.Number ? reader.GetInt32() : 0;
            }
            else if (reader.ValueTextEquals("animeSeason"u8))
            {
                reader.Read();
                (season, year) = ReadSeason(ref reader);
            }
            else if (reader.ValueTextEquals("status"u8))
            {
                reader.Read();
                status = ReadStatus(ref reader);
            }
            else if (reader.ValueTextEquals("score"u8))
            {
                reader.Read();
                score = ReadScore(ref reader);
            }
            else if (reader.ValueTextEquals("synonyms"u8))
                synonyms = ReadStrings(ref reader, share: false);
            else if (reader.ValueTextEquals("studios"u8))
                studios = ReadStrings(ref reader, share: true);
            else if (reader.ValueTextEquals("producers"u8))
                producers = ReadStrings(ref reader, share: true);
            else if (reader.ValueTextEquals("tags"u8))
                tags = ReadStrings(ref reader, share: true);
            else
            {
                reader.Read();
                reader.Skip();
            }
        }

        if (reader.TokenType != JsonTokenType.EndObject || title == null || sourceCount == 0)
            throw new JsonException("An entry has no title or no sources.");

        var id = StableId(malId, aniListId);
        if (id == null)
            return null;

        return new AnimeInfo
        {
            Id = id.Value,
            MalId = malId,
            AniListId = aniListId,
            Title = title,
            Synonyms = synonyms,
            Year = year,
            Format = format,
            ImageUrl = picture ?? string.Empty,
            Score = score,
            SourceCount = sourceCount,
            Tags = tags,
            Studios = studios,
            Producers = producers,
            Season = season,
            Status = status,
            Episodes = episodes,
            Relations = [] // Resolved once all anime are loaded
        };
    }

    /// <summary>Drops the URL hashes added since the counts were <paramref name="sources"/> and <paramref name="related"/>.</summary>
    public void Rollback(int sources, int related)
    {
        SourceKeys.RemoveRange(sources, SourceKeys.Count - sources);
        RelatedKeys.RemoveRange(related, RelatedKeys.Count - related);
    }

    /// <summary>
    /// Stable ID: the MyAnimeList ID, otherwise the AniList ID offset by <see cref="OfflineAnimeRepository.AniListIdOffset"/>.
    /// </summary>
    internal static int? StableId(int? malId, int? aniListId)
    {
        if (malId is { } mal)
            return mal;
        if (aniListId is { } aniList && aniList < int.MaxValue - OfflineAnimeRepository.AniListIdOffset)
            return OfflineAnimeRepository.AniListIdOffset + aniList;
        return null;
    }

    private static int? LastSegmentId(ReadOnlySpan<byte> url) =>
        int.TryParse(url[(url.LastIndexOf((byte)'/') + 1)..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) && id > 0
            ? id
            : null;

    /// <summary>64-bit FNV-1a.</summary>
    private static long Hash(ReadOnlySpan<byte> bytes)
    {
        var hash = 14695981039346656037UL;
        foreach (var b in bytes)
        {
            hash ^= b;
            hash *= 1099511628211UL;
        }

        return unchecked((long)hash);
    }

    private static void ReadArray(ref Utf8JsonReader reader)
    {
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartArray)
            throw new JsonException("Expected an array.");
    }

    /// <summary>The current string token's bytes, unescaped.</summary>
    private ReadOnlySpan<byte> Unescaped(ref Utf8JsonReader reader)
    {
        if (reader.TokenType != JsonTokenType.String)
            throw new JsonException("Expected a string.");
        if (!reader.ValueIsEscaped)
            return reader.ValueSpan;

        if (_bytes.Length < reader.ValueSpan.Length)
            _bytes = new byte[Math.Max(reader.ValueSpan.Length, _bytes.Length * 2)];
        var length = reader.CopyString(_bytes);
        return _bytes.AsSpan(0, length);
    }

    private string[] ReadStrings(ref Utf8JsonReader reader, bool share)
    {
        ReadArray(ref reader);
        _strings.Clear();
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            if (reader.TokenType != JsonTokenType.String)
                throw new JsonException("Expected a string.");
            _strings.Add(share ? Shared(ref reader) : reader.GetString()!);
        }

        return _strings.Count == 0 ? [] : _strings.ToArray();
    }

    private string Shared(ref Utf8JsonReader reader)
    {
        // A UTF-8 string never has more UTF-16 chars than bytes, and unescaping only makes it shorter.
        if (_chars.Length < reader.ValueSpan.Length)
            _chars = new char[Math.Max(reader.ValueSpan.Length, _chars.Length * 2)];
        var value = _chars.AsSpan(0, reader.CopyString(_chars));

        if (_sharedLookup.TryGetValue(value, out var existing))
            return existing;

        var created = new string(value);
        _shared.Add(created);
        return created;
    }

    private static AiringStatus ReadStatus(ref Utf8JsonReader reader) =>
        reader.TokenType != JsonTokenType.String ? AiringStatus.Unknown
        : reader.ValueTextEquals("FINISHED"u8) ? AiringStatus.Finished
        : reader.ValueTextEquals("ONGOING"u8) ? AiringStatus.Ongoing
        : reader.ValueTextEquals("UPCOMING"u8) ? AiringStatus.Upcoming
        : AiringStatus.Unknown;

    private static Format ReadFormat(ref Utf8JsonReader reader) =>
        reader.TokenType != JsonTokenType.String ? Format.Unknown
        : reader.ValueTextEquals("TV"u8) ? Format.TV
        : reader.ValueTextEquals("MOVIE"u8) ? Format.Movie
        : reader.ValueTextEquals("OVA"u8) ? Format.Ova
        : reader.ValueTextEquals("ONA"u8) ? Format.Ona
        : reader.ValueTextEquals("SPECIAL"u8) ? Format.Special
        : Format.Unknown;

    private static (AiringSeason Season, int Year) ReadSeason(ref Utf8JsonReader reader)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            reader.Skip();
            return (AiringSeason.Unknown, 0);
        }

        var season = AiringSeason.Unknown;
        var year = 0;
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            if (reader.ValueTextEquals("season"u8))
            {
                reader.Read();
                season = reader.TokenType != JsonTokenType.String ? AiringSeason.Unknown
                    : reader.ValueTextEquals("WINTER"u8) ? AiringSeason.Winter
                    : reader.ValueTextEquals("SPRING"u8) ? AiringSeason.Spring
                    : reader.ValueTextEquals("SUMMER"u8) ? AiringSeason.Summer
                    : reader.ValueTextEquals("FALL"u8) ? AiringSeason.Fall
                    : AiringSeason.Unknown;
            }
            else if (reader.ValueTextEquals("year"u8))
            {
                reader.Read();
                year = reader.TokenType == JsonTokenType.Number ? reader.GetInt32() : 0;
            }
            else
            {
                reader.Read();
                reader.Skip();
            }
        }

        return (season, year);
    }

    /// <summary>The arithmetic-geometric mean, else the arithmetic mean, else the median.</summary>
    private static double? ReadScore(ref Utf8JsonReader reader)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            reader.Skip();
            return null;
        }

        double? geometric = null, mean = null, median = null;
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            ref var target = ref geometric;
            if (reader.ValueTextEquals("arithmeticMean"u8))
                target = ref mean;
            else if (reader.ValueTextEquals("median"u8))
                target = ref median;
            else if (!reader.ValueTextEquals("arithmeticGeometricMean"u8))
            {
                reader.Read();
                reader.Skip();
                continue;
            }

            reader.Read();
            target = reader.TokenType == JsonTokenType.Number ? reader.GetDouble() : null;
        }

        return geometric ?? mean ?? median;
    }
}
