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
    /// are chosen so that every column/row intersection has a viable amount of anime, which keeps the puzzle both
    /// solvable and challenging:
    /// <list type="bullet">
    /// <item>At most <see cref="GridGenerationOptions.MaxMatchesPerCell"/> anime.</item>
    /// <item>At least the grid's minimum: <see cref="GridGenerationOptions.MinMatchesPerCell"/> minus a random amount
    /// (see <see cref="DrawGridMinimum"/>), lowered further for clues whose answers are popular knowledge
    /// (<see cref="GridGenerationOptions.PopularKnowledgeBoosts"/>).</item>
    /// <item>At most <see cref="GridGenerationOptions.MaxLowCells"/> cells below <see cref="GridGenerationOptions.MinMatchesPerCell"/>.</item>
    /// </list>
    /// Restriction types with a higher weight are preferred (the weight is per type, split across its candidates), and a
    /// grid never contains two conflicting restrictions (see <see cref="RestrictionFamilyExtensions.Conflicts"/>).
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown when no viable grid can be built from the provided anime.</exception>
    public static GridDefinition Generate(AnimeInfo[] anime, GridGenerationOptions options)
    {
        ArgumentNullException.ThrowIfNull(anime);
        ArgumentNullException.ThrowIfNull(options);

        var size = options.Size;
        if (size <= 0)
            return new GridDefinition(null);

        var random = options.Random;
        var context = new SelectionContext(options, DrawGridMinimum(options, random));
        var candidates = PrepareCandidates(anime, options, context);

        for (var attempt = 0; attempt < options.MaxAttempts; attempt++)
        {
            if (TryAttempt(candidates, context, random, c => c.Weight) is { } picked)
                return ToGrid(picked.Columns, picked.Rows);
        }

        throw new InvalidOperationException(
            $"Could not generate a viable {size}x{size} grid from the provided anime within {options.MaxAttempts} attempts.");
    }

    /// <summary>
    /// Generates the hardest grid it can find that still follows every rule of
    /// <see cref="Generate(AnimeInfo[], GridGenerationOptions)"/> (cell minimum and maximum, conflicts, tag limit, recently
    /// used clues), with the minimum fixed at <see cref="GridGenerationOptions.MinMatchesPerCell"/> (no random drop).
    /// Difficulty is <see cref="GridDifficulty"/>.
    /// <para>
    /// First it collects <see cref="HardestGridOptions.SampleGrids"/> valid grids, drawn with a bias toward clues whose
    /// best-known answers are obscure. Then it takes the hardest <see cref="HardestGridOptions.Seeds"/> of them and keeps
    /// swapping the one clue whose replacement makes the grid hardest, until no swap helps.
    /// </para>
    /// </summary>
    /// <param name="obscurity">0 (everyone knows the anime) to 1 (almost nobody does).</param>
    /// <exception cref="InvalidOperationException">Thrown when no viable grid can be built from the provided anime.</exception>
    public static GridDefinition GenerateHardest(AnimeInfo[] anime, GridGenerationOptions options, HardestGridOptions hardest,
        Func<AnimeInfo, double> obscurity) =>
        GenerateHardestWithDifficulty(anime, options, hardest, obscurity).Grid;

    /// <summary>
    /// <see cref="GenerateHardest"/>, also returning the grid's <see cref="GridDifficulty.Grid"/>.
    /// </summary>
    public static (GridDefinition Grid, double Difficulty) GenerateHardestWithDifficulty(AnimeInfo[] anime,
        GridGenerationOptions options, HardestGridOptions hardest, Func<AnimeInfo, double> obscurity)
    {
        ArgumentNullException.ThrowIfNull(anime);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(hardest);
        ArgumentNullException.ThrowIfNull(obscurity);

        var size = options.Size;
        if (size <= 0)
            return (new GridDefinition(null), 0);

        var random = options.Random;
        var context = new SelectionContext(options, options.MinMatchesPerCell);
        var candidates = PrepareCandidates(anime, options, context);
        var scorer = new DifficultyScorer(obscurity, hardest, options.MaxMatchesPerCell, context);

        // Clues whose own best-known answers are obscure come first more often, so the samples already lean hard.
        var bias = candidates.Select(c => c.Weight * (0.05 + Math.Pow(scorer.Alone(c), 2))).ToArray();

        var samples = new List<(List<Candidate> Columns, List<Candidate> Rows, double Difficulty)>();
        var wanted = Math.Max(1, hardest.SampleGrids);
        for (var attempt = 0; attempt < options.MaxAttempts && samples.Count < wanted; attempt++)
        {
            if (TryAttempt(candidates, context, random, c => bias[c.Index]) is { } picked)
                samples.Add((picked.Columns, picked.Rows, scorer.Grid(picked.Columns, picked.Rows)));
        }

        if (samples.Count == 0)
            throw new InvalidOperationException(
                $"Could not generate a viable {size}x{size} grid from the provided anime within {options.MaxAttempts} attempts.");

        var best = samples
            .OrderByDescending(s => s.Difficulty)
            .Take(Math.Max(1, hardest.Seeds))
            .ToList()
            .Select(seed => (seed.Columns, seed.Rows, Difficulty: Improve(seed.Columns, seed.Rows, seed.Difficulty,
                candidates, context, scorer, hardest.MaxImprovementRounds)))
            .MaxBy(s => s.Difficulty);

        return (ToGrid(best.Columns, best.Rows), best.Difficulty);
    }

    /// <summary>
    /// The clues that can be in some cell, with their weights. Throws when there are too few for a grid.
    /// </summary>
    private static List<Candidate> PrepareCandidates(AnimeInfo[] anime, GridGenerationOptions options, SelectionContext context)
    {
        var recentlyUsed = options.RecentlyUsed.Select(r => r.Identity).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var noBoost = options.NoBoost.ToHashSet(StringComparer.OrdinalIgnoreCase);

        var nerfs = new Dictionary<string, double>(options.Nerfs, StringComparer.OrdinalIgnoreCase);

        var viable = BuildCandidates(anime, options)
            .Where(r => !recentlyUsed.Contains(r.Identity))
            .Where(r => !IsNerfedAway(r, nerfs, options.Random))
            .Select(r => (Restriction: r, TypeWeight: WeightOf(r, options)))
            .Where(c => c.TypeWeight > 0)
            .Select(c => (c.Restriction, c.TypeWeight, Matches: anime.Where(c.Restriction.Matches).ToHashSet()))
            .Where(c => c.Matches.Count >= context.LowestCellMinimum)
            .ToList();

        // A type's weight is shared by its candidates, so a type with 300 candidates (tags) isn't 300 times as likely as
        // one with a single candidate.
        var perType = viable.GroupBy(c => c.Restriction.RestrictionDefinition.Name)
            .ToDictionary(g => g.Key, g => g.Count());

        var candidates = viable
            .Select((c, index) => new Candidate(
                index,
                c.Restriction,
                c.TypeWeight / perType[c.Restriction.RestrictionDefinition.Name],
                c.Matches,
                BoostOf(c.Restriction, options),
                noBoost.Contains(c.Restriction.RestrictionDefinition.Name) || noBoost.Contains(c.Restriction.Identity)))
            .ToList();

        var size = options.Size;
        if (candidates.Count < size * 2)
            throw new InvalidOperationException(
                $"Not enough viable restrictions ({candidates.Count}) to build a {size}x{size} grid from the provided anime.");

        return candidates;
    }

    /// <summary>
    /// Rolls whether a nerfed clue sits out this generation. Leaving it out with chance p (rather than lowering its
    /// weight) makes it show up exactly p less often, whatever the other candidates are.
    /// </summary>
    private static bool IsNerfedAway(IAnimeRestriction restriction, Dictionary<string, double> nerfs, Random random) =>
        nerfs.TryGetValue(restriction.Identity, out var chance) && chance > 0 &&
        (chance >= 1 || random.NextDouble() < chance);

    /// <summary>
    /// One attempt: a weighted random order of the candidates, then a backtracking search. Null if it hit a dead end.
    /// </summary>
    private static (List<Candidate> Columns, List<Candidate> Rows)? TryAttempt(IReadOnlyList<Candidate> candidates,
        SelectionContext context, Random random, Func<Candidate, double> weight)
    {
        var size = context.Options.Size;

        // Weighted random order (Efraimidis-Spirakis): preferred types come first more often, others still appear.
        var shuffled = candidates
            .OrderBy(c => -Math.Log(1 - random.NextDouble()) / weight(c))
            .ToList();

        var columns = new List<Candidate>(size);
        var rows = new List<Candidate>(size);
        var used = new HashSet<int>();
        context.StepsLeft = context.Options.MaxStepsPerAttempt;

        return TrySelect(shuffled, size, columns, rows, used, context) ? (columns, rows) : null;
    }

    private static GridDefinition ToGrid(List<Candidate> columns, List<Candidate> rows)
    {
        var pairs = new (IAnimeRestriction Column, IAnimeRestriction Row)[columns.Count];
        for (var i = 0; i < columns.Count; i++)
            pairs[i] = (columns[i].Restriction, rows[i].Restriction);

        return new GridDefinition(null, pairs);
    }

    /// <summary>
    /// Hill climbing: each round makes the single clue swap that raises the grid's difficulty most, keeping every rule.
    /// Changes <paramref name="columns"/> and <paramref name="rows"/> in place and returns the final difficulty.
    /// </summary>
    private static double Improve(List<Candidate> columns, List<Candidate> rows, double difficulty,
        IReadOnlyList<Candidate> candidates, SelectionContext context, DifficultyScorer scorer, int maxRounds)
    {
        for (var round = 0; round < maxRounds; round++)
        {
            var inGrid = columns.Concat(rows).Select(c => c.Index).ToHashSet();
            (List<Candidate> Target, int Slot, Candidate Replacement, double Difficulty)? bestMove = null;

            foreach (var (target, opposite) in new[] { (columns, rows), (rows, columns) })
            {
                for (var slot = 0; slot < target.Count; slot++)
                {
                    var old = target[slot];
                    var others = columns.Concat(rows).Where(c => c.Index != old.Index).ToList();

                    foreach (var candidate in candidates)
                    {
                        if (inGrid.Contains(candidate.Index))
                            continue;
                        if (!FitsComposition(candidate, others, context.Options))
                            continue;
                        if (!opposite.All(o => context.IsViable(candidate, o)))
                            continue;

                        target[slot] = candidate;
                        var valid = LowCells(columns, rows, context) <= context.Options.MaxLowCells;
                        var score = valid ? scorer.Grid(columns, rows) : double.MinValue;
                        target[slot] = old;

                        if (score > (bestMove?.Difficulty ?? difficulty) + 1e-9)
                            bestMove = (target, slot, candidate, score);
                    }
                }
            }

            if (bestMove is not { } move)
                break;

            move.Target[move.Slot] = move.Replacement;
            difficulty = move.Difficulty;
        }

        return difficulty;
    }

    /// <summary>
    /// The grid's cell minimum: <see cref="GridGenerationOptions.MinMatchesPerCell"/> minus an exponentially distributed
    /// amount with mean <see cref="GridGenerationOptions.MinMatchesFuzzMean"/>, never below
    /// <see cref="GridGenerationOptions.MinMatchesFloor"/>. Small drops are common, big ones rare. A mean of 0 turns it off.
    /// </summary>
    public static int DrawGridMinimum(GridGenerationOptions options, Random random)
    {
        var top = options.MinMatchesPerCell;
        if (options.MinMatchesFuzzMean <= 0)
            return top;

        var floor = Math.Min(top, Math.Max(1, options.MinMatchesFloor));
        var drop = -Math.Log(1 - random.NextDouble()) * options.MinMatchesFuzzMean;
        return Math.Max(floor, top - (int)Math.Round(drop, MidpointRounding.AwayFromZero));
    }

    /// <summary>
    /// Every clue the generator may pick from <paramref name="anime"/> with these options, before the recently-used
    /// filter and the per-cell match checks. Clues whose type weight is 0 are included (see <see cref="WeightOf"/>).
    /// </summary>
    public static IReadOnlyList<IAnimeRestriction> CandidateClues(AnimeInfo[] anime, GridGenerationOptions options) =>
        BuildCandidates(anime, options).ToList();

    /// <summary>
    /// The configured weight of the restriction's type; 0 or less means the generator never picks it.
    /// </summary>
    public static double WeightOf(IAnimeRestriction restriction, GridGenerationOptions options) =>
        options.TypeWeights.TryGetValue(restriction.RestrictionDefinition.Name, out var weight) ? weight : options.DefaultTypeWeight;

    /// <summary>
    /// The Popular Knowledge Boost of a restriction: its exact identity ("Popular:100") first, then its type ("Popular"),
    /// else 1 (no boost).
    /// </summary>
    public static double BoostOf(IAnimeRestriction restriction, GridGenerationOptions options)
    {
        var boosts = options.PopularKnowledgeBoosts;
        if (boosts.Count == 0)
            return 1;

        foreach (var (key, value) in boosts)
            if (string.Equals(key, restriction.Identity, StringComparison.OrdinalIgnoreCase))
                return Math.Clamp(value, 0, 1);

        foreach (var (key, value) in boosts)
            if (string.Equals(key, restriction.RestrictionDefinition.Name, StringComparison.OrdinalIgnoreCase))
                return Math.Clamp(value, 0, 1);

        return 1;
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
        SelectionContext context)
    {
        if (columns.Count == size && rows.Count == size)
            return true;

        // Keep both axes balanced so cross-constraints are discovered as early as possible.
        var addColumn = columns.Count <= rows.Count;
        var opposite = addColumn ? rows : columns;
        var target = addColumn ? columns : rows;
        var lowCells = LowCells(columns, rows, context);

        foreach (var candidate in candidates)
        {
            if (used.Contains(candidate.Index))
                continue;

            // An order that leads into a dead end can take ages to search exhaustively; a fresh order is cheaper.
            if (--context.StepsLeft < 0)
                return false;

            if (!FitsComposition(candidate, columns.Concat(rows).ToList(), context.Options))
                continue;

            if (!opposite.All(o => context.IsViable(candidate, o)))
                continue;

            if (lowCells + opposite.Count(o => context.IsLow(candidate, o)) > context.Options.MaxLowCells)
                continue;

            target.Add(candidate);
            used.Add(candidate.Index);

            if (TrySelect(candidates, size, columns, rows, used, context))
                return true;

            target.RemoveAt(target.Count - 1);
            used.Remove(candidate.Index);
        }

        return false;
    }

    private static int LowCells(List<Candidate> columns, List<Candidate> rows, SelectionContext context)
    {
        var count = 0;
        foreach (var column in columns)
        foreach (var row in rows)
            if (context.IsLow(column, row))
                count++;
        return count;
    }

    /// <summary>
    /// No two conflicting restrictions (see <see cref="RestrictionFamilyExtensions.Conflicts"/>), and at most
    /// <see cref="GridGenerationOptions.MaxTagsPerGrid"/> tags.
    /// </summary>
    private static bool FitsComposition(Candidate candidate, IReadOnlyCollection<Candidate> chosen, GridGenerationOptions options)
    {
        if (chosen.Any(c => RestrictionFamilyExtensions.Conflicts(candidate.Restriction, c.Restriction)))
            return false;

        if (candidate.Restriction.RestrictionDefinition.Family == RestrictionFamily.Tag &&
            chosen.Count(c => c.Restriction.RestrictionDefinition.Family == RestrictionFamily.Tag) >= options.MaxTagsPerGrid)
            return false;

        return true;
    }

    /// <summary>
    /// Per-generation state: the grid's minimum and the cached cell sizes of candidate pairs.
    /// </summary>
    private sealed class SelectionContext(GridGenerationOptions options, int gridMinimum)
    {
        private readonly Dictionary<(int, int), int> _cellSizes = new();

        public GridGenerationOptions Options { get; } = options;
        public int GridMinimum { get; } = gridMinimum;

        /// <summary>
        /// Candidates the current attempt may still look at.
        /// </summary>
        public int StepsLeft { get; set; }

        /// <summary>
        /// The smallest minimum any cell can have; candidates with fewer matches can't be in any cell.
        /// </summary>
        public int LowestCellMinimum => Options.PopularKnowledgeBoosts.Count > 0
            ? Math.Min(GridMinimum, Math.Max(1, Options.AbsoluteMinMatches))
            : GridMinimum;

        /// <summary>
        /// The grid minimum, scaled by the lower boost of the two clues, but never below
        /// <see cref="GridGenerationOptions.AbsoluteMinMatches"/>. A no-boost clue cancels any boost.
        /// </summary>
        public int CellMinimum(Candidate a, Candidate b)
        {
            if (a.NoBoost || b.NoBoost)
                return GridMinimum;

            var factor = Math.Min(a.Boost, b.Boost);
            if (factor >= 1)
                return GridMinimum;

            return Math.Min(GridMinimum, Math.Max(Math.Max(1, Options.AbsoluteMinMatches), (int)Math.Ceiling(GridMinimum * factor)));
        }

        public bool IsViable(Candidate a, Candidate b)
        {
            var size = CellSize(a, b);
            return size <= Options.MaxMatchesPerCell && size >= CellMinimum(a, b);
        }

        /// <summary>
        /// A cell below <see cref="GridGenerationOptions.MinMatchesPerCell"/>, which only a fuzzed minimum or a boost allows.
        /// </summary>
        public bool IsLow(Candidate a, Candidate b) => CellSize(a, b) < Options.MinMatchesPerCell;

        /// <summary>
        /// The anime matching both.
        /// </summary>
        public List<AnimeInfo> Intersection(Candidate a, Candidate b)
        {
            var (smaller, larger) = a.Matches.Count <= b.Matches.Count ? (a.Matches, b.Matches) : (b.Matches, a.Matches);
            return smaller.Where(larger.Contains).ToList();
        }

        /// <summary>
        /// The number of anime matching both, counted up to one past <see cref="GridGenerationOptions.MaxMatchesPerCell"/>.
        /// </summary>
        private int CellSize(Candidate a, Candidate b)
        {
            var key = a.Index < b.Index ? (a.Index, b.Index) : (b.Index, a.Index);
            if (_cellSizes.TryGetValue(key, out var cached))
                return cached;

            var (smaller, larger) = a.Matches.Count <= b.Matches.Count ? (a.Matches, b.Matches) : (b.Matches, a.Matches);

            var intersection = 0;
            foreach (var animeInfo in smaller)
            {
                if (!larger.Contains(animeInfo))
                    continue;

                intersection++;
                if (intersection > Options.MaxMatchesPerCell)
                    break;
            }

            _cellSizes[key] = intersection;
            return intersection;
        }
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

        foreach (var range in EpisodeCount.Generated)
            if (anime.Any(a => EpisodeCount.InRange(range, a)))
                yield return new EpisodeCount(range);

        foreach (var trait in TitleTrait.Generated)
            if (anime.Any(a => a.TitleTraits.HasFlag(trait)))
                yield return new TitleTrait(trait);

        // Only letters enough well-known anime start with, like tags.
        var wellKnownLetters = new Dictionary<char, int>();
        foreach (var a in wellKnown)
            if (TitleTraitsOf.FirstLetter(a.Title) is { } letter)
                wellKnownLetters[letter] = wellKnownLetters.GetValueOrDefault(letter) + 1;
        foreach (var letter in anime.Select(a => TitleTraitsOf.FirstLetter(a.Title)).OfType<char>().Distinct())
            if (IsRecognizable(wellKnownLetters.GetValueOrDefault(letter)))
                yield return new TitleStartsWith(letter.ToString());

        foreach (var format in anime.Select(a => a.Format).Where(f => f != AnimeFormat.Unknown).Distinct())
            yield return new FormatRestriction(format);

        foreach (var source in Enum.GetValues<SourceMaterial>())
            yield return new BasedOn(source);

        // Decades before 2000 are too hard to fill; older anime come as one range instead.
        foreach (var decade in anime.Where(a => a.Year >= ReleaseDecade.FirstGenerated).Select(a => a.Year / 10 * 10).Distinct())
            yield return new ReleaseDecade(decade);

        foreach (var year in ReleasedBefore.Generated)
            if (anime.Any(a => new ReleasedBefore(year).Matches(a)))
                yield return new ReleasedBefore(year);

        foreach (var minScore in options.ScoreThresholds)
            yield return new Score(minScore);

        foreach (var rank in options.TopThresholds)
            yield return new Top(rank);

        if (anime.Any(a => a.PopularityRank != null))
            foreach (var rank in options.PopularThresholds)
                yield return new Popular(rank);

        if (options.UnpopularThreshold > 0 && anime.Any(a => a.PopularityKnown))
            yield return new Unpopular(options.UnpopularThreshold);
    }

    private static Dictionary<string, int> CountValues(IEnumerable<AnimeInfo> anime, Func<AnimeInfo, IEnumerable<string>> values)
    {
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var a in anime)
        foreach (var value in values(a).Distinct(StringComparer.OrdinalIgnoreCase))
            counts[value] = counts.GetValueOrDefault(value) + 1;
        return counts;
    }

    /// <summary>
    /// <see cref="GridDifficulty"/> of cells and grids made of candidates, cached per pair.
    /// </summary>
    private sealed class DifficultyScorer(Func<AnimeInfo, double> obscurity, HardestGridOptions options, int maxMatches,
        SelectionContext context)
    {
        private readonly Dictionary<AnimeInfo, double> _obscurity = new();
        private readonly Dictionary<(int, int), double> _cells = new();

        private double Obscurity(AnimeInfo anime)
        {
            if (!_obscurity.TryGetValue(anime, out var value))
                _obscurity[anime] = value = Math.Clamp(obscurity(anime), 0, 1);
            return value;
        }

        /// <summary>
        /// The difficulty of a cell with only this clue: how obscure its best-known answers are.
        /// </summary>
        public double Alone(Candidate candidate) =>
            GridDifficulty.Cell(candidate.Matches, Obscurity, options, maxMatches);

        public double Cell(Candidate a, Candidate b)
        {
            var key = a.Index < b.Index ? (a.Index, b.Index) : (b.Index, a.Index);
            if (!_cells.TryGetValue(key, out var value))
                _cells[key] = value = GridDifficulty.Cell(context.Intersection(a, b), Obscurity, options, maxMatches);
            return value;
        }

        public double Grid(List<Candidate> columns, List<Candidate> rows)
        {
            var cells = new List<double>(columns.Count * rows.Count);
            foreach (var column in columns)
            foreach (var row in rows)
                cells.Add(Cell(column, row));
            return GridDifficulty.Grid(cells, options);
        }
    }

    private sealed record Candidate(int Index, IAnimeRestriction Restriction, double Weight, HashSet<AnimeInfo> Matches, double Boost, bool NoBoost);
}
