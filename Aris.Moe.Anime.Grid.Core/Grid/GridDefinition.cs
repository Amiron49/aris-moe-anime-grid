using Aris.Moe.Anime.Grid.Core.Anime;
using Aris.Moe.Anime.Grid.Core.Grid.Restriction;
using AnimeFormat = Aris.Moe.Anime.Grid.Core.Anime.Format;
using FormatRestriction = Aris.Moe.Anime.Grid.Core.Grid.Restriction.Format;

namespace Aris.Moe.Anime.Grid.Core.Grid;

/// <summary>
/// Defines a grid for an Anime Grid puzzle
/// </summary>
public class GridDefinition
{
    public Guid Id { get; }
    public IAnimeRestriction[] Columns { get; }
    public IAnimeRestriction[] Rows { get; }

    public GridDefinition(Guid? id, params (IAnimeRestriction Column, IAnimeRestriction Row)[] restrictionPairs)
    {
        Id = id ?? Guid.NewGuid();
        Columns = restrictionPairs.Select(p => p.Column).ToArray();
        Rows = restrictionPairs.Select(p => p.Row).ToArray();
    }

    /// <summary>
    /// All column and row restrictions.
    /// </summary>
    public IEnumerable<IAnimeRestriction> Restrictions => Columns.Concat(Rows);

    /// <summary>
    /// Whether any restriction is about when an anime aired. Search results hide the year on such grids.
    /// </summary>
    public bool IsDateRelated => Restrictions.Any(r => r.RestrictionDefinition.IsDateRelated);

    /// <summary>
    /// Generates a solvable square grid of the given side <paramref name="size"/> with default options.
    /// </summary>
    public static GridDefinition Generate(AnimeInfo[] anime, uint size) =>
        Generate(anime, new GridGenerationOptions { Size = (int)size });

    /// <summary>
    /// Generates a solvable, square <see cref="GridDefinition"/> from the provided anime pool. Column and row restrictions
    /// are chosen so that every column/row intersection is covered by a viable amount of anime (between
    /// <see cref="GridGenerationOptions.MinMatchesPerCell"/> and <see cref="GridGenerationOptions.MaxMatchesPerCell"/>),
    /// which keeps the puzzle both solvable and challenging. Restriction types with a higher weight are preferred, and a
    /// grid never contains two restrictions of the same limited family (see <see cref="RestrictionFamily"/>).
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown when no viable grid can be built from the provided anime.</exception>
    public static GridDefinition Generate(AnimeInfo[] anime, GridGenerationOptions options)
    {
        ArgumentNullException.ThrowIfNull(anime);
        ArgumentNullException.ThrowIfNull(options);

        var size = options.Size;
        if (size <= 0)
            return new GridDefinition(null);

        var recentlyUsed = options.RecentlyUsed.Select(r => r.Identity).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var candidates = BuildCandidates(anime, options)
            .Where(r => !recentlyUsed.Contains(r.Identity))
            .Select(r => (Restriction: r, Weight: WeightOf(r, options)))
            .Where(c => c.Weight > 0)
            .Select((c, index) => new Candidate(index, c.Restriction, c.Weight, anime.Where(c.Restriction.Matches).ToHashSet()))
            .Where(c => c.Matches.Count >= options.MinMatchesPerCell)
            .Select((c, index) => c with { Index = index })
            .ToList();

        if (candidates.Count < size * 2)
            throw new InvalidOperationException(
                $"Not enough viable restrictions ({candidates.Count}) to build a {size}x{size} grid from the provided anime.");

        var random = options.Random;
        var viabilityCache = new Dictionary<(int, int), bool>();

        for (var attempt = 0; attempt < options.MaxAttempts; attempt++)
        {
            // Weighted random order (Efraimidis-Spirakis): preferred types come first more often, others still appear.
            var shuffled = candidates
                .OrderBy(c => -Math.Log(1 - random.NextDouble()) / c.Weight)
                .ToList();

            var columns = new List<Candidate>(size);
            var rows = new List<Candidate>(size);
            var used = new HashSet<int>();

            if (!TrySelect(shuffled, size, columns, rows, used, viabilityCache, options))
                continue;

            var pairs = new (IAnimeRestriction Column, IAnimeRestriction Row)[size];
            for (var i = 0; i < size; i++)
                pairs[i] = (columns[i].Restriction, rows[i].Restriction);

            return new GridDefinition(null, pairs);
        }

        throw new InvalidOperationException(
            $"Could not generate a viable {size}x{size} grid from the provided anime within {options.MaxAttempts} attempts.");
    }

    private static double WeightOf(IAnimeRestriction restriction, GridGenerationOptions options) =>
        options.TypeWeights.TryGetValue(restriction.RestrictionDefinition.Name, out var weight) ? weight : options.DefaultTypeWeight;

    /// <summary>
    /// Fills the column and row selections one restriction at a time using backtracking, ensuring every already-chosen
    /// column/row intersection stays viable.
    /// </summary>
    private static bool TrySelect(
        IReadOnlyList<Candidate> candidates,
        int size,
        List<Candidate> columns,
        List<Candidate> rows,
        HashSet<int> used,
        Dictionary<(int, int), bool> viabilityCache,
        GridGenerationOptions options)
    {
        if (columns.Count == size && rows.Count == size)
            return true;

        // Keep both axes balanced so cross-constraints are discovered as early as possible.
        var addColumn = columns.Count <= rows.Count;
        var opposite = addColumn ? rows : columns;
        var target = addColumn ? columns : rows;

        foreach (var candidate in candidates)
        {
            if (used.Contains(candidate.Index))
                continue;

            if (!FitsComposition(candidate, columns, rows, options))
                continue;

            if (!opposite.All(o => IsViable(candidate, o, viabilityCache, options)))
                continue;

            target.Add(candidate);
            used.Add(candidate.Index);

            if (TrySelect(candidates, size, columns, rows, used, viabilityCache, options))
                return true;

            target.RemoveAt(target.Count - 1);
            used.Remove(candidate.Index);
        }

        return false;
    }

    /// <summary>
    /// At most one restriction per limited family, and at most <see cref="GridGenerationOptions.MaxTagsPerGrid"/> tags.
    /// </summary>
    private static bool FitsComposition(Candidate candidate, List<Candidate> columns, List<Candidate> rows, GridGenerationOptions options)
    {
        var family = candidate.Restriction.RestrictionDefinition.Family;
        var chosen = columns.Concat(rows);

        if (family.IsLimitedToOnePerGrid() && chosen.Any(c => c.Restriction.RestrictionDefinition.Family == family))
            return false;

        if (family == RestrictionFamily.Tag &&
            chosen.Count(c => c.Restriction.RestrictionDefinition.Family == RestrictionFamily.Tag) >= options.MaxTagsPerGrid)
            return false;

        return true;
    }

    /// <summary>
    /// A pair of restrictions is viable if the amount of anime matching both lies within the configured bounds.
    /// </summary>
    private static bool IsViable(Candidate a, Candidate b, Dictionary<(int, int), bool> cache, GridGenerationOptions options)
    {
        var key = a.Index < b.Index ? (a.Index, b.Index) : (b.Index, a.Index);
        if (cache.TryGetValue(key, out var cached))
            return cached;

        var (smaller, larger) = a.Matches.Count <= b.Matches.Count ? (a.Matches, b.Matches) : (b.Matches, a.Matches);

        var intersection = 0;
        var viable = true;
        foreach (var animeInfo in smaller)
        {
            if (!larger.Contains(animeInfo))
                continue;

            intersection++;
            if (intersection > options.MaxMatchesPerCell)
            {
                viable = false;
                break;
            }
        }

        var result = viable && intersection >= options.MinMatchesPerCell;
        cache[key] = result;
        return result;
    }

    /// <summary>
    /// The anime most players would recognize: the AniList popularity list when it's loaded, otherwise the top
    /// <see cref="GridGenerationOptions.WellKnownPoolSize"/> anime by rating rank.
    /// </summary>
    public static AnimeInfo[] WellKnownPool(AnimeInfo[] anime, GridGenerationOptions options)
    {
        var popular = anime.Where(a => a.PopularityRank != null).ToArray();
        if (popular.Length > 0)
            return popular;

        return anime.Where(a => a.Top != null && a.Top <= options.WellKnownPoolSize).ToArray();
    }

    /// <summary>
    /// Builds the pool of possible restrictions derived from the values actually present in the anime pool.
    /// </summary>
    private static IEnumerable<IAnimeRestriction> BuildCandidates(AnimeInfo[] anime, GridGenerationOptions options)
    {
        var excludedTags = options.ExcludedTags.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var wellKnown = options.MinWellKnownMatches > 0 ? WellKnownPool(anime, options) : anime;
        var minimumWellKnown = options.MinWellKnownMatches;

        // The quality filter only applies when there is a well-known pool to compare against.
        bool IsRecognizable(int wellKnownCount) => minimumWellKnown <= 0 || wellKnown.Length == 0 || wellKnownCount >= minimumWellKnown;

        var wellKnownTagCounts = CountValues(wellKnown, a => a.Tags);
        foreach (var tag in anime.SelectMany(a => a.Tags).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (excludedTags.Contains(tag))
                continue;
            if (IsRecognizable(wellKnownTagCounts.GetValueOrDefault(tag)))
                yield return new Tag(tag);
        }

        var wellKnownStudioCounts = CountValues(wellKnown, a => a.Studios);
        foreach (var studio in anime.SelectMany(a => a.Studios).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (IsRecognizable(wellKnownStudioCounts.GetValueOrDefault(studio)))
                yield return new Studio(studio);
        }

        var wellKnownProducerCounts = CountValues(wellKnown, a => a.Producers);
        foreach (var producer in anime.SelectMany(a => a.Producers).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (IsRecognizable(wellKnownProducerCounts.GetValueOrDefault(producer)))
                yield return new Producer(producer);
        }

        // No Season restrictions: players found them hard to recall and no fun. Grids that already have one still load
        // and grade (Season stays a known restriction); new grids just never get one.

        foreach (var range in anime.Select(a => EpisodeCount.RangeOf(a.Episodes)).OfType<EpisodeRange>().Distinct())
            yield return new EpisodeCount(range);

        foreach (var format in anime.Select(a => a.Format).Where(f => f != AnimeFormat.Unknown).Distinct())
            yield return new FormatRestriction(format);

        foreach (var source in Enum.GetValues<SourceMaterial>())
            yield return new BasedOn(source);

        foreach (var decade in anime.Where(a => a.Year > 0).Select(a => a.Year / 10 * 10).Distinct())
            yield return new ReleaseDecade(decade);

        foreach (var minScore in options.ScoreThresholds)
            yield return new Score(minScore);

        foreach (var rank in options.TopThresholds)
            yield return new Top(rank);

        if (anime.Any(a => a.PopularityRank != null))
            foreach (var rank in options.PopularThresholds)
                yield return new Popular(rank);
    }

    private static Dictionary<string, int> CountValues(IEnumerable<AnimeInfo> anime, Func<AnimeInfo, IEnumerable<string>> values)
    {
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var a in anime)
        foreach (var value in values(a).Distinct(StringComparer.OrdinalIgnoreCase))
            counts[value] = counts.GetValueOrDefault(value) + 1;
        return counts;
    }

    private sealed record Candidate(int Index, IAnimeRestriction Restriction, double Weight, HashSet<AnimeInfo> Matches);
}
