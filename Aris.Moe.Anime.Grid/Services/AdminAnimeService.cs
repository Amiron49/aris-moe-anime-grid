using System.Collections.Concurrent;
using Aris.Moe.Anime.Grid.Core;
using Aris.Moe.Anime.Grid.Core.Anime;
using Aris.Moe.Anime.Grid.Core.Daily;
using Aris.Moe.Anime.Grid.Core.Grid;
using Aris.Moe.Anime.Grid.Core.Grid.Restriction;
using Aris.Moe.Anime.Grid.Core.Popularity;
using Aris.Moe.Anime.Grid.Core.Scoring;
using Aris.Moe.Anime.Grid.Core.Search;
using Aris.Moe.Anime.Grid.Dtos;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.Services;

/// <summary>
/// Lets admins look up any anime, playable or not, and see every fact the game holds or works out about it.
/// </summary>
public class AdminAnimeService(
    IAnimeRepository repository,
    IAnimeSearch search,
    IAnimeRarity rarity,
    IAnimePopularity popularity,
    IAnimePopularityLookup popularityLookup,
    ObscurityProxyProvider proxyProvider,
    IPuzzleClock clock,
    IOptionsMonitor<DailyPuzzleOptions> dailyOptions,
    IOptionsMonitor<RestrictionOptions> restrictionOptions)
{
    public const int MaxResults = 50;

    private readonly Lock _cluesLock = new();
    private CluePool? _clues;

    /// <summary>
    /// Finds anime by ID (the app's, MyAnimeList's or AniList's), by a MyAnimeList or AniList link, or by part of a title
    /// or synonym. Unlike the players' search, unplayable anime are included and matching is plain substring.
    /// </summary>
    public async Task<AdminAnimeSearchResultDto[]> Search(string? query, int max)
    {
        var q = query?.Trim() ?? string.Empty;
        if (q.Length == 0)
            return [];

        var everything = await repository.GetEverything();
        var today = clock.Today;
        IEnumerable<AnimeInfo> hits;

        if (IdIn(q) is { } id)
        {
            var linkSite = q.Contains("anilist.co", StringComparison.OrdinalIgnoreCase) ? "anilist"
                : q.Contains("myanimelist.net", StringComparison.OrdinalIgnoreCase) ? "mal"
                : null;
            hits = everything.Where(a => linkSite switch
            {
                "anilist" => a.AniListId == id,
                "mal" => a.MalId == id,
                _ => a.Id == id || a.MalId == id || a.AniListId == id
            });
        }
        else
        {
            var needle = TitleNormalizer.Normalize(q);
            if (needle.Length == 0)
                return [];

            hits = everything
                .Select(a => (Anime: a, Rank: TitleRank(a, needle)))
                .Where(x => x.Rank >= 0)
                .OrderBy(x => x.Rank)
                .ThenByDescending(x => x.Anime.SourceCount)
                .ThenBy(x => x.Anime.Title.Length)
                .Select(x => x.Anime);
        }

        return hits.Take(max).Select(a => new AdminAnimeSearchResultDto(
            a.Id,
            a.Title,
            a.Year > 0 ? a.Year : null,
            a.Format.ToString(),
            string.IsNullOrEmpty(a.ImageUrl) ? null : a.ImageUrl,
            PlayablePool.IsPlayable(a, today))).ToArray();
    }

    /// <summary>
    /// The ID in a plain number or the last number of a MyAnimeList or AniList link.
    /// </summary>
    private static int? IdIn(string q)
    {
        if (int.TryParse(q, out var plain))
            return plain;

        foreach (var marker in new[] { "myanimelist.net/anime/", "anilist.co/anime/" })
        {
            var at = q.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (at < 0)
                continue;
            var digits = new string(q[(at + marker.Length)..].TakeWhile(char.IsDigit).ToArray());
            if (int.TryParse(digits, out var id))
                return id;
        }

        return null;
    }

    /// <summary>
    /// 0 exact title, 1 title starts with it, 2 title contains it, 3 a synonym contains it, -1 no match.
    /// </summary>
    private static int TitleRank(AnimeInfo anime, string needle)
    {
        var title = TitleNormalizer.Normalize(anime.Title);
        if (title == needle) return 0;
        if (title.StartsWith(needle, StringComparison.Ordinal)) return 1;
        if (title.Contains(needle, StringComparison.Ordinal)) return 2;
        return anime.Synonyms.Any(s => TitleNormalizer.Normalize(s).Contains(needle, StringComparison.Ordinal)) ? 3 : -1;
    }

    public async Task<AdminAnimeDto?> Inspect(int id, CancellationToken ct)
    {
        var anime = await repository.Get(id);
        if (anime == null)
            return null;

        var today = clock.Today;
        var reason = PlayablePool.WhyNotPlayable(anime, today);
        var clues = await Clues();
        var restrictions = restrictionOptions.CurrentValue;

        var matched = new List<AdminAnimeClueDto>();
        foreach (var clue in clues.Candidates.Where(c => c.Matches(anime)))
        {
            matched.Add(new AdminAnimeClueDto(
                clue.RestrictionDefinition.Name,
                clue.Identity,
                clue.Explain(),
                clue.Describe(),
                GridDefinition.WeightOf(clue, clues.Options),
                await search.PossibleMatches(clue)));
        }

        var excludedTags = restrictions.EffectiveExcludedTags.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var tags = anime.Tags.Select(t => Value(t, new Tag(t), clues,
            excludedTags.Contains(t) ? "Excluded from tag clues in the settings (Restrictions:ExcludedTags)." : null)).ToArray();
        var studios = anime.Studios.Select(s => Value(s, new Studio(s), clues, null)).ToArray();
        var producers = anime.Producers.Select(p => Value(p, new Producer(p), clues, null)).ToArray();

        var relations = anime.Relations
            .Select(r => r.Related)
            .Select(r => new AdminAnimeRelationDto(r.Id, r.Title, r.Year, r.Format.ToString(), PlayablePool.IsPlayable(r, today)))
            .ToArray();

        var traits = Enum.GetValues<TitleTraits>()
            .Where(t => t != TitleTraits.None && anime.TitleTraits.HasFlag(t))
            .Select(t => t.ToString())
            .ToArray();

        return new AdminAnimeDto(
            anime.Id,
            anime.MalId,
            anime.AniListId,
            anime.Title,
            anime.Synonyms,
            anime.Format.ToString(),
            anime.Episodes,
            anime.Year,
            anime.Season.ToString(),
            anime.Status.ToString(),
            anime.Score,
            anime.SourceCount,
            string.IsNullOrEmpty(anime.ImageUrl) ? null : anime.ImageUrl,
            tags,
            studios,
            producers,
            relations,
            reason == null,
            reason,
            reason == null ? anime.Top : null,
            traits,
            TitleTraitsOf.FirstLetter(anime.Title)?.ToString(),
            await Popularity(anime, ct),
            await Rarity(anime, ct),
            matched.ToArray());
    }

    private static AdminAnimeValueDto Value(string name, IAnimeRestriction clue, CluePool clues, string? excluded)
    {
        if (clues.Identities.Contains(clue.Identity))
        {
            return GridDefinition.WeightOf(clue, clues.Options) > 0
                ? new AdminAnimeValueDto(name, true, null)
                : new AdminAnimeValueDto(name, false, $"{clue.RestrictionDefinition.Name} clues are turned off (weight 0).");
        }

        return new AdminAnimeValueDto(name, false, excluded ??
            (clues.Options.MinWellKnownMatches > 0
                ? $"Fewer than {clues.Options.MinWellKnownMatches} of the {clues.Options.WellKnownPoolSize} best-known playable anime have it."
                : "No playable anime has it."));
    }

    private async Task<AdminAnimePopularityDto> Popularity(AnimeInfo anime, CancellationToken ct)
    {
        var entry = popularity.Get(anime);
        var users = entry?.Popularity;
        if (users == null && popularity.IsLoaded)
            users = await popularityLookup.LookupPopularity(anime, ct);

        return new AdminAnimePopularityDto(popularity.IsLoaded, entry?.Rank, popularity.Count, users, popularity.FetchedAt);
    }

    private async Task<AdminAnimeRarityDto> Rarity(AnimeInfo anime, CancellationToken ct)
    {
        var (obscurity, from) = await rarity.Measure(anime, ct);
        var source = from switch
        {
            RaritySource.TopList => "AniList top list",
            RaritySource.Lookup => "AniList lookup",
            _ => "Local estimate"
        };
        var cellScore = rarity.ToCellScore(obscurity);
        var local = (await proxyProvider.Get()).Get(anime);
        return new AdminAnimeRarityDto(obscurity, cellScore, rarity.Tier(cellScore).ToString(), source, local);
    }

    /// <summary>
    /// The generator's candidate clues whose label or identity contains <paramref name="query"/>, shortest label first.
    /// </summary>
    public async Task<IAnimeRestriction[]> SearchClues(string? query, int max)
    {
        var q = query?.Trim() ?? string.Empty;
        var clues = await Clues();
        return clues.Candidates
            .Where(c => GridDefinition.WeightOf(c, clues.Options) > 0)
            .Where(c => q.Length == 0 ||
                        c.Explain().Contains(q, StringComparison.OrdinalIgnoreCase) ||
                        c.Identity.Contains(q, StringComparison.OrdinalIgnoreCase))
            .OrderBy(c => c.Explain().Length)
            .ThenBy(c => c.Explain(), StringComparer.OrdinalIgnoreCase)
            .Take(Math.Clamp(max, 1, MaxResults))
            .ToArray();
    }

    /// <summary>
    /// The candidate clue with this identity, or null if the generator would never pick it.
    /// </summary>
    public async Task<IAnimeRestriction?> FindClue(string identity)
    {
        var clues = await Clues();
        return clues.Candidates.FirstOrDefault(c => string.Equals(c.Identity, identity, StringComparison.OrdinalIgnoreCase) &&
                                                    GridDefinition.WeightOf(c, clues.Options) > 0);
    }

    /// <summary>
    /// The rating ranks that <see cref="MatchCounts"/> counts within.
    /// </summary>
    public static readonly int[] MatchCountTops = [1000, 500, 250, 100];

    /// <summary>
    /// How many playable anime match the clue, in all and within each of <see cref="MatchCountTops"/> (by rating rank).
    /// Cached per clue until the playable pool changes.
    /// </summary>
    public async Task<ClueMatchCountsDto> MatchCounts(IAnimeRestriction clue)
    {
        var pool = await repository.GetAll();
        var cache = _matchCounts;
        if (!ReferenceEquals(cache.Pool, pool))
            _matchCounts = cache = new MatchCountCache(pool, new ConcurrentDictionary<string, ClueMatchCountsDto>(StringComparer.OrdinalIgnoreCase));

        return cache.Counts.GetOrAdd(clue.Identity, _ =>
        {
            var matches = pool.Where(clue.Matches).ToList();
            return new ClueMatchCountsDto(matches.Count,
                MatchCountTops.Select(top => new ClueTopMatchesDto(top, matches.Count(a => a.Top is { } rank && rank <= top))).ToArray());
        });
    }

    private MatchCountCache _matchCounts = new([], new ConcurrentDictionary<string, ClueMatchCountsDto>());

    private sealed record MatchCountCache(AnimeInfo[] Pool, ConcurrentDictionary<string, ClueMatchCountsDto> Counts);

    /// <summary>
    /// The generator's candidate clues for the current playable pool and settings. Rebuilt when either changes.
    /// </summary>
    private async Task<CluePool> Clues()
    {
        var pool = await repository.GetAll();
        var daily = dailyOptions.CurrentValue;
        var restrictions = restrictionOptions.CurrentValue;

        lock (_cluesLock)
        {
            var current = _clues;
            if (current != null && ReferenceEquals(current.Pool, pool) && ReferenceEquals(current.Daily, daily) &&
                ReferenceEquals(current.Restrictions, restrictions))
                return current;

            var options = DailyPuzzleService.GenerationOptions(daily, restrictions);
            var candidates = GridDefinition.CandidateClues(pool, options);
            current = new CluePool(pool, daily, restrictions, options, candidates,
                candidates.Select(c => c.Identity).ToHashSet(StringComparer.OrdinalIgnoreCase));
            _clues = current;
            return current;
        }
    }

    private sealed record CluePool(
        AnimeInfo[] Pool,
        DailyPuzzleOptions Daily,
        RestrictionOptions Restrictions,
        GridGenerationOptions Options,
        IReadOnlyList<IAnimeRestriction> Candidates,
        HashSet<string> Identities);
}
