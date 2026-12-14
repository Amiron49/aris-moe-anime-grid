namespace Aris.Moe.Anime.Grid.Core.Nerfs;

/// <summary>
/// The active nerfs: clues that should show up less often in new grids.
/// </summary>
public interface IRestrictionNerfs
{
    /// <summary>
    /// Clue identity (<see cref="Grid.IAnimeRestriction.Identity"/>) to the chance, 0 to 1, that the clue is left out of a
    /// generation. 1 is a ban.
    /// </summary>
    Task<IReadOnlyDictionary<string, double>> DropChances(CancellationToken ct = default);
}
