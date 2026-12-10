using Aris.Moe.Anime.Grid.Core.Grid;
using Microsoft.Extensions.Caching.Memory;

namespace Aris.Moe.Anime.Grid.Services;

/// <summary>
/// Generated grids an admin is looking at but hasn't kept yet. They live in memory only, for <see cref="Lifetime"/> or
/// until a restart, and are stored only once the admin confirms (as a day's grid or a special grid).
/// </summary>
public class GridDrafts(IMemoryCache cache)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(1);

    private static object Key(Guid id) => ("grid-draft", id);

    public void Add(GridDefinition grid) =>
        cache.Set(Key(grid.Id), grid, new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = Lifetime, Size = 1 });

    public GridDefinition? Get(Guid id) => cache.TryGetValue(Key(id), out GridDefinition? grid) ? grid : null;

    /// <summary>
    /// Forgets a draft once it has been kept, so it can't be used twice.
    /// </summary>
    public void Remove(Guid id) => cache.Remove(Key(id));
}
