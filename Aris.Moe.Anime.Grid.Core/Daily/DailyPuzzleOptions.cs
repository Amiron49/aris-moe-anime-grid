using System.ComponentModel.DataAnnotations;
using Aris.Moe.Anime.Grid.Core.Grid;

namespace Aris.Moe.Anime.Grid.Core.Daily;

/// <summary>
/// Configuration section "DailyPuzzle".
/// </summary>
public class DailyPuzzleOptions : IValidatableObject
{
    public const string SectionName = "DailyPuzzle";

    /// <summary>
    /// IANA time zone whose calendar date is "today". The puzzle rolls over at midnight in this zone.
    /// </summary>
    public string TimeZone { get; set; } = "UTC";

    public int GridSize { get; set; } = 3;

    /// <summary>
    /// Grids are generated for today and this many days ahead.
    /// </summary>
    public int ScheduleDaysAhead { get; set; } = 7;

    public int MinMatchesPerCell { get; set; } = 50;

    /// <summary>
    /// Each grid lowers its cell minimum by a random amount with this mean (exponential: small drops common, big ones
    /// rare). 0 turns it off.
    /// </summary>
    public double MinMatchesFuzzMean { get; set; } = 4;

    /// <summary>
    /// The random drop never takes the minimum below this. Above <see cref="MinMatchesPerCell"/> it has no effect.
    /// </summary>
    public int MinMatchesFloor { get; set; } = 30;

    /// <summary>
    /// At most this many cells per grid may have fewer than <see cref="MinMatchesPerCell"/> anime.
    /// </summary>
    public int MaxLowCells { get; set; } = 2;

    /// <summary>
    /// No Popular Knowledge Boost takes a cell below this many anime.
    /// </summary>
    public int AbsoluteMinMatches { get; set; } = 5;
    public int MaxMatchesPerCell { get; set; } = 1000;
    public int MaxGenerationAttempts { get; set; } = 250;

    /// <summary>
    /// A restriction isn't used again within this many days of a grid that used it.
    /// </summary>
    public int RestrictionCooldownDays { get; set; } = 7;

    public int MaxTagsPerGrid { get; set; } = 3;

    /// <summary>
    /// How often the scheduler checks that upcoming days have a grid.
    /// </summary>
    public TimeSpan ScheduleInterval { get; set; } = TimeSpan.FromHours(1);

    /// <summary>
    /// How long the scheduler waits before trying again after a failed run (for example while the anime data is still
    /// downloading on a fresh deploy).
    /// </summary>
    public TimeSpan RetryInterval { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The "hardest" generation mode admins can pick, and how difficulty is measured.
    /// </summary>
    public HardestGridOptions Hardest { get; set; } = new();

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (GridSize < 1)
            yield return new ValidationResult("GridSize must be at least 1.", [nameof(GridSize)]);
        if (MinMatchesPerCell < 1)
            yield return new ValidationResult("MinMatchesPerCell must be at least 1.", [nameof(MinMatchesPerCell)]);
        if (MinMatchesPerCell >= MaxMatchesPerCell)
            yield return new ValidationResult("MinMatchesPerCell must be smaller than MaxMatchesPerCell.", [nameof(MinMatchesPerCell), nameof(MaxMatchesPerCell)]);
        if (ScheduleDaysAhead < 0)
            yield return new ValidationResult("ScheduleDaysAhead must not be negative.", [nameof(ScheduleDaysAhead)]);
        if (RestrictionCooldownDays < 0)
            yield return new ValidationResult("RestrictionCooldownDays must not be negative.", [nameof(RestrictionCooldownDays)]);
        if (MinMatchesFloor < 1)
            yield return new ValidationResult("MinMatchesFloor must be at least 1.", [nameof(MinMatchesFloor)]);
        if (AbsoluteMinMatches < 1)
            yield return new ValidationResult("AbsoluteMinMatches must be at least 1.", [nameof(AbsoluteMinMatches)]);
        if (MaxLowCells < 0)
            yield return new ValidationResult("MaxLowCells must not be negative.", [nameof(MaxLowCells)]);
        if (MinMatchesFuzzMean < 0)
            yield return new ValidationResult("MinMatchesFuzzMean must not be negative.", [nameof(MinMatchesFuzzMean)]);
        if (MaxGenerationAttempts < 1)
            yield return new ValidationResult("MaxGenerationAttempts must be at least 1.", [nameof(MaxGenerationAttempts)]);

        string? error = null;
        try
        {
            TimeZoneInfo.FindSystemTimeZoneById(TimeZone);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            error = $"Unknown time zone '{TimeZone}'.";
        }

        if (error != null)
            yield return new ValidationResult(error, [nameof(TimeZone)]);
    }
}
