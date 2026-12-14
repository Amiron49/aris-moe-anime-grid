using Aris.Moe.Anime.Grid.Core.Nerfs;
using Microsoft.EntityFrameworkCore;

namespace Aris.Moe.Anime.Grid.DataAccess;

/// <summary>
/// Reads the active nerfs for the grid generator.
/// </summary>
public class RestrictionNerfStore(GridDbContext db) : IRestrictionNerfs
{
    public async Task<IReadOnlyDictionary<string, double>> DropChances(CancellationToken ct = default)
    {
        var nerfs = await db.RestrictionNerfs.AsNoTracking()
            .Where(n => n.DropChance > 0)
            .Select(n => new { n.Identity, n.DropChance })
            .ToListAsync(ct);

        var result = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var nerf in nerfs)
            result[nerf.Identity] = Math.Clamp(nerf.DropChance, 0, 1);
        return result;
    }
}
