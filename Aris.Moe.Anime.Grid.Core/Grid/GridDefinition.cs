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
    public int Id { get; }
    public IAnimeRestriction[] Columns { get; }
    public IAnimeRestriction[] Rows { get; }

    public GridDefinition(int id, params (IAnimeRestriction Column, IAnimeRestriction Row)[] restrictionPairs)
    {
        Id = id;
        Columns = restrictionPairs.Select(p => p.Column).ToArray();
        Rows = restrictionPairs.Select(p => p.Row).ToArray();
    }

    private const int MinimumViableAnimeBetweenTwoRestrictions = 50;
    private const int MaximumViableAnimeBetweenTwoRestrictions = 1000;

    /// <summary>
    /// Generates a solvable, square <see cref="GridDefinition"/> of the given side <paramref name="size"/> from the
    /// provided anime pool. Column and row restrictions are chosen so that every column/row intersection is covered by
    /// a viable amount of anime (between <see cref="MinimumViableAnimeBetweenTwoRestrictions"/> and
    /// <see cref="MaximumViableAnimeBetweenTwoRestrictions"/> entries), which keeps the puzzle both solvable and challenging.
    /// </summary>
    /// <param name="anime">The pool of anime the grid is built from.</param>
    /// <param name="size">The side length of the (square) grid.</param>
    /// <exception cref="InvalidOperationException">Thrown when no viable grid can be built from the provided anime.</exception>
    public static GridDefinition Generate(AnimeInfo[] anime, uint size)
    {
        ArgumentNullException.ThrowIfNull(anime);

        var intSize = (int)size;

        if (intSize == 0)
            return new GridDefinition(GenerateId());

        var candidates = BuildCandidates(anime)
            .Select((restriction, index) => new Candidate(index, restriction, anime.Where(restriction.Matches).ToHashSet()))
            .Where(c => c.Matches.Count >= MinimumViableAnimeBetweenTwoRestrictions)
            .Select((c, index) => c with { Index = index })
            .ToList();

        if (candidates.Count < intSize * 2)
            throw new InvalidOperationException(
                $"Not enough viable restrictions ({candidates.Count}) to build a {size}x{size} grid from the provided anime.");

        var random = Random.Shared;
        var viabilityCache = new Dictionary<(int, int), bool>();
        const int maxAttempts = 250;

        for (var attempt = 0; attempt < maxAttempts; attempt++)
        {
            var shuffled = candidates.OrderBy(_ => random.Next()).ToList();

            var columns = new List<Candidate>(intSize);
            var rows = new List<Candidate>(intSize);
            var used = new HashSet<int>();

            if (!TrySelect(shuffled, intSize, columns, rows, used, viabilityCache))
                continue;

            var pairs = new (IAnimeRestriction Column, IAnimeRestriction Row)[intSize];
            for (var i = 0; i < intSize; i++)
                pairs[i] = (columns[i].Restriction, rows[i].Restriction);

            return new GridDefinition(GenerateId(), pairs);
        }

        throw new InvalidOperationException(
            $"Could not generate a viable {size}x{size} grid from the provided anime within {maxAttempts} attempts.");
    }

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
        Dictionary<(int, int), bool> viabilityCache)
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

            if (!opposite.All(o => IsViable(candidate, o, viabilityCache)))
                continue;

            target.Add(candidate);
            used.Add(candidate.Index);

            if (TrySelect(candidates, size, columns, rows, used, viabilityCache))
                return true;

            target.RemoveAt(target.Count - 1);
            used.Remove(candidate.Index);
        }

        return false;
    }

    /// <summary>
    /// A pair of restrictions is viable if the amount of anime matching both lies within the configured bounds.
    /// </summary>
    private static bool IsViable(Candidate a, Candidate b, Dictionary<(int, int), bool> cache)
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
            if (intersection > MaximumViableAnimeBetweenTwoRestrictions)
            {
                viable = false;
                break;
            }
        }

        var result = viable && intersection >= MinimumViableAnimeBetweenTwoRestrictions;
        cache[key] = result;
        return result;
    }

    /// <summary>
    /// Builds the pool of possible restrictions derived from the values actually present in the anime pool.
    /// </summary>
    private static IEnumerable<IAnimeRestriction> BuildCandidates(AnimeInfo[] anime)
    {
        foreach (var tag in anime.SelectMany(a => a.Tags).Distinct(StringComparer.OrdinalIgnoreCase))
            yield return new Tag(tag);

        foreach (var studio in anime.SelectMany(a => a.Studios).Distinct(StringComparer.OrdinalIgnoreCase))
            yield return new Studio(studio);

        foreach (var format in anime.Select(a => a.Format).Where(f => f != AnimeFormat.Unknown).Distinct())
            yield return new FormatRestriction(format);

        foreach (var source in Enum.GetValues<SourceMaterial>())
            yield return new BasedOn(source);

        foreach (var decade in anime.Where(a => a.Year > 0).Select(a => a.Year / 10 * 10).Distinct())
            yield return new ReleaseDecade(decade);

        foreach (var minScore in new[] { 6.0, 6.5, 7.0, 7.5, 8.0, 8.5, 9.0 })
            yield return new Score(minScore);

        foreach (var rank in new[] { 10, 50, 100, 250, 500, 1000 })
            yield return new Top(rank);
    }

    private static int GenerateId() => Random.Shared.Next(1, int.MaxValue);

    private sealed record Candidate(int Index, IAnimeRestriction Restriction, HashSet<AnimeInfo> Matches);
}