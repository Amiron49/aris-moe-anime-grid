using Aris.Moe.Anime.Grid.Core.Grid;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.Services;

/// <summary>
/// Generated grids an admin is looking at but hasn't kept yet. They are stored as temporary grids (like practice
/// grids), so they survive a restart, and are deleted by <see cref="TemporaryGridCleanupService"/> once
/// <see cref="TemporaryGridOptions.DraftLifetime"/> has passed unless the admin keeps them (as a day's grid or a
/// special grid).
/// </summary>
public class GridDrafts(IGridRepository grids, IOptionsMonitor<TemporaryGridOptions> options)
{
    public Task Add(GridDefinition grid) =>
        grids.SaveTemporary(grid, TemporaryGridKind.Draft, null, options.CurrentValue.DraftLifetime);

    public async Task<GridDefinition?> Get(Guid id) =>
        (await grids.GetTemporary(id, TemporaryGridKind.Draft))?.Grid;

    /// <summary>
    /// Keeps a draft for good, so it no longer expires and can't be kept twice. Returns false if it was already kept.
    /// </summary>
    public Task<bool> Keep(Guid id) => grids.KeepTemporary(id);
}
