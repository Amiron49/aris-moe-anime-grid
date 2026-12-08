using System.ComponentModel.DataAnnotations;
using Aris.Moe.Anime.Grid.Core.Daily;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace Aris.Moe.Anime.Grid.Core.Tests;

public class PuzzleClockTests
{
    private static PuzzleClock Clock(DateTimeOffset now, string zone = "UTC") =>
        new(new FakeTimeProvider(now), new StaticOptions(new DailyPuzzleOptions { TimeZone = zone }));

    [Test]
    public async Task Utc_RollsOverAtMidnight()
    {
        var before = Clock(new DateTimeOffset(2026, 12, 8, 23, 59, 59, TimeSpan.Zero));
        var after = Clock(new DateTimeOffset(2026, 12, 9, 0, 0, 0, TimeSpan.Zero));

        await Assert.That(before.Today).IsEqualTo(new DateOnly(2026, 12, 8));
        await Assert.That(after.Today).IsEqualTo(new DateOnly(2026, 12, 9));
        await Assert.That(before.NextRollover).IsEqualTo(new DateTimeOffset(2026, 12, 9, 0, 0, 0, TimeSpan.Zero));
    }

    [Test]
    public async Task OtherTimeZone_UsesLocalDate()
    {
        // 23:30 UTC is already the next day in Berlin (UTC+1 in December).
        var clock = Clock(new DateTimeOffset(2026, 12, 8, 23, 30, 0, TimeSpan.Zero), "Europe/Berlin");

        await Assert.That(clock.Today).IsEqualTo(new DateOnly(2026, 12, 9));
        await Assert.That(clock.NextRollover).IsEqualTo(new DateTimeOffset(2026, 12, 9, 23, 0, 0, TimeSpan.Zero));
    }

    [Test]
    public async Task Options_Validation()
    {
        static List<ValidationResult> Validate(DailyPuzzleOptions o)
        {
            var results = new List<ValidationResult>();
            Validator.TryValidateObject(o, new ValidationContext(o), results, true);
            return results;
        }

        await Assert.That(Validate(new DailyPuzzleOptions())).IsEmpty();
        await Assert.That(Validate(new DailyPuzzleOptions { GridSize = 0 })).IsNotEmpty();
        await Assert.That(Validate(new DailyPuzzleOptions { MinMatchesPerCell = 100, MaxMatchesPerCell = 50 })).IsNotEmpty();
        await Assert.That(Validate(new DailyPuzzleOptions { TimeZone = "Mars/Olympus" })).IsNotEmpty();
    }

    private sealed class StaticOptions(DailyPuzzleOptions value) : IOptionsMonitor<DailyPuzzleOptions>
    {
        public DailyPuzzleOptions CurrentValue => value;
        public DailyPuzzleOptions Get(string? name) => value;
        public IDisposable? OnChange(Action<DailyPuzzleOptions, string?> listener) => null;
    }
}
