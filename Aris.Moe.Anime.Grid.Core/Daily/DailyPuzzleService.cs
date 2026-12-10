using Aris.Moe.Anime.Grid.Core.Anime;
using Aris.Moe.Anime.Grid.Core.Grid;
using Aris.Moe.Anime.Grid.Core.Scoring;
using Aris.Moe.Anime.Grid.Core.Search;
using FluentResults;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.Core.Daily;

public interface IDailyPuzzleService
{
    /// <summary>
    /// The grid of <paramref name="date"/>. For today, a missing grid is generated on demand.
    /// </summary>
    Task<GridDefinition?> GetForDate(DateOnly date, CancellationToken ct = default);

    /// <summary>
    /// Generates and assigns a grid if <paramref name="date"/> has none yet. Fails if it already has one.
    /// </summary>
    Task<Result<GridDefinition>> GenerateForDate(DateOnly date, CancellationToken ct = default);

    /// <summary>
    /// <see cref="GenerateForDate(DateOnly, CancellationToken)"/> with a choice of generation mode.
    /// </summary>
    Task<Result<GridDefinition>> GenerateForDate(DateOnly date, GridGenerationRequest? request, CancellationToken ct = default);

    /// <summary>
    /// Replaces the grid of <paramref name="date"/> with a new one. Fails if it has already been played, unless
    /// <paramref name="force"/> is set: then the plays of the old grid are voided (see
    /// <see cref="IGridRepository.ReplaceForDate"/>).
    /// </summary>
    Task<Result<ReplacedGrid>> ReplaceForDate(DateOnly date, bool force = false, CancellationToken ct = default);

    /// <summary>
    /// <see cref="ReplaceForDate(DateOnly, bool, CancellationToken)"/> with a choice of generation mode.
    /// </summary>
    Task<Result<ReplacedGrid>> ReplaceForDate(DateOnly date, bool force, GridGenerationRequest? request,
        CancellationToken ct = default);

    /// <summary>
    /// Generates and saves a custom grid: no date, playable only through its link, never counted in stats. The daily
    /// clue cooldown doesn't apply.
    /// </summary>
    Task<Result<CustomGrid>> GenerateCustom(GridGenerationRequest? request, string? name, CancellationToken ct = default);

    /// <summary>
    /// Makes sure today and the next <see cref="DailyPuzzleOptions.ScheduleDaysAhead"/> days have a grid.
    /// Never touches dates that already have one. Returns how many grids were created.
    /// </summary>
    Task<Result<int>> EnsureScheduled(CancellationToken ct = default);

    /// <summary>
    /// How many anime match each cell of the grid.
    /// </summary>
    Task<int[]> PossibleMatches(GridDefinition grid);

    /// <summary>
    /// How hard the grid and each of its cells is (see <see cref="GridDifficulty"/>), from 0 to 1.
    /// </summary>
    Task<GridDifficultyReport> Difficulty(GridDefinition grid);
}

/// <summary>
/// How a grid is generated.
/// </summary>
public enum GridGenerationMode
{
    /// <summary>
    /// The usual random grid within the configured cell limits.
    /// </summary>
    Normal,

    /// <summary>
    /// The hardest grid the generator can find that still keeps every cell limit (see
    /// <see cref="GridDefinition.GenerateHardest"/>).
    /// </summary>
    Hardest
}

/// <param name="Mode">Normal or hardest.</param>
/// <param name="MinMatchesPerCell">Overrides the configured cell minimum and turns off its random drop and the
/// popular-knowledge boosts, so every cell has at least this many matches. Null keeps the
/// configured one.</param>
public record GridGenerationRequest(GridGenerationMode Mode = GridGenerationMode.Normal, int? MinMatchesPerCell = null);

/// <param name="Grid">The whole grid, 0 to 1.</param>
/// <param name="Cells">Per cell, in index order, 0 to 1.</param>
public record GridDifficultyReport(double Grid, double[] Cells);

public class DailyPuzzleService(
    IGridRepository gridRepository,
    IAnimeRepository animeRepository,
    IAnimeSearch animeSearch,
    IPuzzleClock clock,
    IOptionsMonitor<DailyPuzzleOptions> dailyOptions,
    IOptionsMonitor<RestrictionOptions> restrictionOptions,
    ILogger<DailyPuzzleService> logger,
    IAnimeRarity? rarity = null) : IDailyPuzzleService
{
    private static readonly SemaphoreSlim GenerationLock = new(1, 1);

    public async Task<GridDefinition?> GetForDate(DateOnly date, CancellationToken ct = default)
    {
        var grid = await gridRepository.GetByDate(date);
        if (grid != null || date != clock.Today)
            return grid;

        // Today must always have a grid. If the scheduler hasn't made one, make it now.
        logger.LogWarning("No grid scheduled for today ({Date}); generating one on demand.", date);
        var generated = await GenerateForDate(date, ct);
        return generated.IsSuccess ? generated.Value : await gridRepository.GetByDate(date);
    }

    public Task<Result<GridDefinition>> GenerateForDate(DateOnly date, CancellationToken ct = default) =>
        GenerateForDate(date, null, ct);

    public async Task<Result<GridDefinition>> GenerateForDate(DateOnly date, GridGenerationRequest? request,
        CancellationToken ct = default)
    {
        await GenerationLock.WaitAsync(ct);
        try
        {
            if (await gridRepository.GetByDate(date) != null)
                return Result.Fail($"{date:yyyy-MM-dd} already has a grid.");

            var generated = await Generate(date, request);
            if (generated.IsFailed)
                return generated;

            await gridRepository.Save(generated.Value);
            if (!await gridRepository.AssignToDate(generated.Value.Id, date))
                return Result.Fail($"{date:yyyy-MM-dd} already has a grid.");

            logger.LogInformation("Scheduled grid {GridId} for {Date}: {Restrictions}", generated.Value.Id, date,
                string.Join(", ", generated.Value.Restrictions.Select(r => r.Explain())));
            return generated;
        }
        finally
        {
            GenerationLock.Release();
        }
    }

    public Task<Result<ReplacedGrid>> ReplaceForDate(DateOnly date, bool force = false, CancellationToken ct = default) =>
        ReplaceForDate(date, force, null, ct);

    public async Task<Result<ReplacedGrid>> ReplaceForDate(DateOnly date, bool force, GridGenerationRequest? request,
        CancellationToken ct = default)
    {
        await GenerationLock.WaitAsync(ct);
        try
        {
            var existing = await gridRepository.GetByDate(date);
            var plays = existing == null ? 0 : await gridRepository.CountPlays(existing.Id);
            if (plays > 0 && !force)
                return Result.Fail(new GridAlreadyPlayedError(date, plays));

            var generated = await Generate(date, request);
            if (generated.IsFailed)
                return generated.ToResult<ReplacedGrid>();

            int voided;
            try
            {
                voided = await gridRepository.ReplaceForDate(date, generated.Value, force);
            }
            catch (GridAlreadyPlayedException)
            {
                return Result.Fail(new GridAlreadyPlayedError(date, await gridRepository.CountPlays(existing!.Id)));
            }

            if (voided > 0)
                logger.LogWarning("Replaced the played grid {OldGridId} of {Date} with {GridId}; voided {Plays} plays.",
                    existing!.Id, date, generated.Value.Id, voided);
            return Result.Ok(new ReplacedGrid(generated.Value, voided));
        }
        finally
        {
            GenerationLock.Release();
        }
    }

    public async Task<Result<CustomGrid>> GenerateCustom(GridGenerationRequest? request, string? name,
        CancellationToken ct = default)
    {
        await GenerationLock.WaitAsync(ct);
        try
        {
            var generated = await Generate(null, request);
            if (generated.IsFailed)
                return generated.ToResult<CustomGrid>();

            await gridRepository.SaveCustom(generated.Value, name);
            logger.LogInformation("Created custom grid {GridId}: {Restrictions}", generated.Value.Id,
                string.Join(", ", generated.Value.Restrictions.Select(r => r.Explain())));
            return (await gridRepository.GetCustom(generated.Value.Id))!;
        }
        finally
        {
            GenerationLock.Release();
        }
    }

    public async Task<Result<int>> EnsureScheduled(CancellationToken ct = default)
    {
        if (!animeRepository.IsLoaded && (await animeRepository.GetAll()).Length == 0)
            return Result.Fail("The anime data isn't loaded yet.");

        var today = clock.Today;
        var created = 0;
        var errors = new List<IError>();

        for (var offset = 0; offset <= dailyOptions.CurrentValue.ScheduleDaysAhead; offset++)
        {
            ct.ThrowIfCancellationRequested();
            var date = today.AddDays(offset);
            if (await gridRepository.GetByDate(date) != null)
                continue;

            var result = await GenerateForDate(date, ct);
            if (result.IsSuccess)
                created++;
            else
                errors.AddRange(result.Errors);
        }

        return errors.Count == 0 ? Result.Ok(created) : Result.Fail<int>(errors);
    }

    public async Task<int[]> PossibleMatches(GridDefinition grid)
    {
        var counts = new int[grid.Slots];
        for (var i = 0; i < grid.Slots; i++)
        {
            var pair = grid.GetByIndex((uint)i)!.Value;
            counts[i] = await animeSearch.PossibleMatches(pair.Column, pair.Row);
        }

        return counts;
    }

    public async Task<GridDifficultyReport> Difficulty(GridDefinition grid)
    {
        var hardest = dailyOptions.CurrentValue.Hardest;
        var maxMatches = dailyOptions.CurrentValue.MaxMatchesPerCell;
        var proxy = rarity == null ? new ObscurityProxy(await animeRepository.GetAll()) : null;

        var cells = new double[grid.Slots];
        for (var i = 0; i < grid.Slots; i++)
        {
            var pair = grid.GetByIndex((uint)i)!.Value;
            var matches = await animeSearch.Matches(pair.Column, pair.Row);

            var obscurity = new Dictionary<int, double>(matches.Length);
            foreach (var anime in matches)
                obscurity[anime.Id] = proxy?.Get(anime) ?? await rarity!.EstimateObscurity(anime);

            cells[i] = GridDifficulty.Cell(matches, a => obscurity[a.Id], hardest, maxMatches);
        }

        return new GridDifficultyReport(GridDifficulty.Grid(cells, hardest), cells);
    }

    /// <summary>
    /// The generator settings for daily grids, from the configuration.
    /// </summary>
    public static GridGenerationOptions GenerationOptions(DailyPuzzleOptions daily, RestrictionOptions restrictions,
        IReadOnlyCollection<IAnimeRestriction>? recentlyUsed = null) => new()
    {
        Size = daily.GridSize,
        MinMatchesPerCell = daily.MinMatchesPerCell,
        MaxMatchesPerCell = daily.MaxMatchesPerCell,
        MinMatchesFuzzMean = daily.MinMatchesFuzzMean,
        MinMatchesFloor = daily.MinMatchesFloor,
        MaxLowCells = daily.MaxLowCells,
        AbsoluteMinMatches = daily.AbsoluteMinMatches,
        MaxAttempts = daily.MaxGenerationAttempts,
        MaxTagsPerGrid = daily.MaxTagsPerGrid,
        RecentlyUsed = recentlyUsed ?? [],
        TypeWeights = restrictions.TypeWeights,
        ExcludedTags = restrictions.EffectiveExcludedTags,
        MinWellKnownMatches = restrictions.MinWellKnownMatches,
        WellKnownPoolSize = restrictions.WellKnownPoolSize,
        PopularThresholds = restrictions.EffectivePopularThresholds,
        PopularKnowledgeBoosts = restrictions.PopularKnowledgeBoosts,
        NoBoost = restrictions.EffectiveNoBoost,
        UnpopularThreshold = restrictions.UnpopularThreshold
    };

    /// <param name="date">The day the grid is for; null for a custom grid, which skips the clue cooldown.</param>
    private async Task<Result<GridDefinition>> Generate(DateOnly? date, GridGenerationRequest? request)
    {
        var anime = await animeRepository.GetAll();
        if (anime.Length == 0)
            return Result.Fail("The anime data isn't loaded yet.");

        var daily = dailyOptions.CurrentValue;
        var restrictions = restrictionOptions.CurrentValue;
        var cooldown = daily.RestrictionCooldownDays;
        var recentlyUsed = cooldown > 0 && date is { } day
            ? await gridRepository.GetRestrictionsUsedBetween(day.AddDays(-cooldown), day.AddDays(cooldown), except: day)
            : [];
        var what = date is { } d ? $"{d:yyyy-MM-dd}" : "a custom grid";

        var options = GenerationOptions(daily, restrictions, recentlyUsed);
        if (request?.MinMatchesPerCell is { } minimum)
        {
            if (minimum < 1 || minimum >= options.MaxMatchesPerCell)
                return Result.Fail($"The cell minimum must be between 1 and {options.MaxMatchesPerCell - 1}.");

            options.MinMatchesPerCell = minimum;
            options.MinMatchesFuzzMean = 0;
            // A minimum the admin asked for is a hard floor: popular-knowledge boosts may not take a cell below it.
            options.AbsoluteMinMatches = minimum;
        }

        try
        {
            if (request?.Mode != GridGenerationMode.Hardest)
                return Result.Ok(GridDefinition.Generate(anime, options));

            var obscurity = await ObscurityOf(anime);
            var (grid, difficulty) = GridDefinition.GenerateHardestWithDifficulty(anime, options, daily.Hardest, obscurity);
            logger.LogInformation("Generated the hardest grid for {Date} with difficulty {Difficulty:0.00}.", what, difficulty);
            return Result.Ok(grid);
        }
        catch (InvalidOperationException ex)
        {
            logger.LogError(ex, "Could not generate a grid for {Date}.", what);
            return Result.Fail(new Error($"Could not generate a grid for {what}.").CausedBy(ex));
        }
    }

    /// <summary>
    /// Obscurity of every anime without any AniList requests (top list or local estimate).
    /// </summary>
    private async Task<Func<AnimeInfo, double>> ObscurityOf(AnimeInfo[] anime)
    {
        if (rarity == null)
            return new ObscurityProxy(anime).Get;

        var values = new Dictionary<int, double>(anime.Length);
        foreach (var a in anime)
            values[a.Id] = await rarity.EstimateObscurity(a);
        return a => values.GetValueOrDefault(a.Id, 1);
    }
}

/// <summary>
/// The new grid of a date, and how many plays of the old one were voided.
/// </summary>
public record ReplacedGrid(GridDefinition Grid, int VoidedPlays);

public class GridAlreadyPlayedError(DateOnly date, int plays)
    : Error($"The grid for {date:yyyy-MM-dd} has already been played {plays} {(plays == 1 ? "time" : "times")}. Replacing it voids those plays.")
{
    public int Plays { get; } = plays;
}
