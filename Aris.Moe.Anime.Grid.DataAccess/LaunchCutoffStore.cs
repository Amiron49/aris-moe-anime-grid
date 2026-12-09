using System.Globalization;
using Aris.Moe.Anime.Grid.Core.Daily;
using Aris.Moe.Anime.Grid.DataAccess.Models;
using Microsoft.EntityFrameworkCore;

namespace Aris.Moe.Anime.Grid.DataAccess;

/// <summary>
/// Remembers the loaded cutoff for the whole app, so most requests don't read the settings table.
/// </summary>
public class LaunchCutoffCache
{
    public static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(1);

    private readonly Lock _lock = new();
    private (DateOnly? Value, DateTimeOffset LoadedAt)? _entry;

    public bool TryGet(DateTimeOffset now, out DateOnly? value)
    {
        lock (_lock)
        {
            if (_entry is { } entry && now - entry.LoadedAt < MaxAge)
            {
                value = entry.Value;
                return true;
            }
        }

        value = null;
        return false;
    }

    public void Store(DateOnly? value, DateTimeOffset now)
    {
        lock (_lock)
            _entry = (value, now);
    }
}

public class LaunchCutoffStore(GridDbContext db, LaunchCutoffCache cache, TimeProvider timeProvider) : ILaunchCutoff
{
    public const string Key = "LaunchCutoff";

    public async Task<DateOnly?> Get(CancellationToken ct = default)
    {
        var now = timeProvider.GetUtcNow();
        if (cache.TryGet(now, out var cached))
            return cached;

        var text = await db.Settings.AsNoTracking().Where(s => s.Key == Key).Select(s => s.Value).FirstOrDefaultAsync(ct);
        var value = DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date
            : (DateOnly?)null;
        cache.Store(value, now);
        return value;
    }

    public async Task Set(DateOnly? firstVisibleDate, CancellationToken ct = default)
    {
        var text = firstVisibleDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var setting = await db.Settings.FirstOrDefaultAsync(s => s.Key == Key, ct);
        if (setting == null)
            db.Settings.Add(new DbSetting { Key = Key, Value = text });
        else
            setting.Value = text;
        await db.SaveChangesAsync(ct);
        cache.Store(firstVisibleDate, timeProvider.GetUtcNow());
    }
}
