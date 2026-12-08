using System.Text.Json;
using Aris.Moe.Anime.Grid.Core;
using Aris.Moe.Anime.Grid.Core.Anime;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.DataAccess.OfflineAnimeDb;

public class OfflineAnimeRepository : IAnimeRepository
{
    private readonly string _filePath;
    private AnimeInfo[]? _cache;
    private readonly JsonSerializerOptions _options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public OfflineAnimeRepository(IOptions<OfflineAnimeOptions> options)
    {
        _filePath = options.Value.FilePath;
    }

    public async Task<AnimeInfo[]> GetAll()
    {
        if (_cache != null)
            return _cache;

        var lines = await File.ReadAllLinesAsync(_filePath);
        var temp = new List<(OfflineAnime offline, AnimeInfo core)>();

        // Skip the first line (metadata)
        foreach (var line in lines.Skip(1))
        {
            if (string.IsNullOrWhiteSpace(line))
                continue;

            var offlineAnime = JsonSerializer.Deserialize<OfflineAnime>(line, _options);
            if (offlineAnime != null)
            {
                temp.Add((offlineAnime, MapToCore(offlineAnime)));
            }
        }

        // Build URL to Core Map for relation resolution
        var urlToCore = new Dictionary<string, AnimeInfo>();
        foreach (var (offline, core) in temp)
        {
            foreach (var source in offline.Sources)
            {
                urlToCore[source] = core;
            }
        }

        // Resolve relations
        foreach (var (offline, core) in temp)
        {
            var relations = new List<Relation>();
            foreach (var relatedUrl in offline.RelatedAnime)
            {
                if (urlToCore.TryGetValue(relatedUrl, out var relatedCore))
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

        // Calculate Top rank based on Score
        var ranked = temp
            .Select(t => t.core)
            .OrderByDescending(c => c.Score ?? 0)
            .ToList();

        for (var i = 0; i < ranked.Count; i++)
        {
            ranked[i].Top = i + 1;
        }

        _cache = temp.Select(t => t.core).ToArray();
        return _cache;
    }

    public Task InsertOrUpdate(AnimeInfo[] anime)
    {
        // For now, we don't support updating the JSONL file via this repository
        return Task.CompletedTask;
    }

    private AnimeInfo MapToCore(OfflineAnime offline)
    {
        return new AnimeInfo
        {
            Id = ExtractId(offline.Sources),
            MalId = TryExtractSourceId(offline.Sources, MalSourceMarker),
            AniListId = TryExtractSourceId(offline.Sources, AniListSourceMarker),
            Title = offline.Title,
            Synonyms = offline.Synonyms,
            Year = offline.AnimeSeason.Year ?? 0,
            Format = MapFormat(offline.Type),
            ImageUrl = offline.Picture,
            Score = offline.Score?.WeightedMean ?? offline.Score?.ArithmeticMean,
            Tags = offline.Tags,
            Studios = offline.Studios,
            Relations = [] // Relations need to be resolved after all animes are loaded
        };
    }

    private const string MalSourceMarker = "myanimelist.net/anime/";
    private const string AniListSourceMarker = "anilist.co/anime/";

    private static int? TryExtractSourceId(string[] sources, string marker)
    {
        var source = sources.FirstOrDefault(s => s.Contains(marker));
        return source != null && int.TryParse(source.Split('/').Last(), out var id) ? id : null;
    }

    private int ExtractId(string[] sources)
    {
        // Try to get MAL ID first
        var malSource = sources.FirstOrDefault(s => s.Contains("myanimelist.net/anime/"));
        if (malSource != null && int.TryParse(malSource.Split('/').Last(), out var malId))
            return malId;

        // Try to get AniList ID
        var aniListSource = sources.FirstOrDefault(s => s.Contains("anilist.co/anime/"));
        if (aniListSource != null && int.TryParse(aniListSource.Split('/').Last(), out var aniListId))
            return aniListId;

        // Fallback to a hash of the first source
        return sources[0].GetHashCode();
    }

    private Format MapFormat(AnimeType type) => type switch
    {
        AnimeType.TV => Format.TV,
        AnimeType.MOVIE => Format.Movie,
        AnimeType.OVA => Format.Ova,
        AnimeType.ONA => Format.Ona,
        AnimeType.SPECIAL => Format.Special,
        _ => Format.Unknown
    };
}
