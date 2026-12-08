using Aris.Moe.Anime.Grid.Core.Anime;

namespace Aris.Moe.Anime.Grid.Core;

public interface IAnimeRepository
{
    /// <summary>
    /// All known anime. The returned array is replaced (never mutated) when the data is reloaded, so callers can use
    /// reference equality to detect a reload.
    /// </summary>
    Task<AnimeInfo[]> GetAll();

    /// <summary>
    /// Looks up a single anime by its stable <see cref="AnimeInfo.Id"/>.
    /// </summary>
    Task<AnimeInfo?> Get(int id);

    /// <summary>
    /// Whether anime data has been loaded successfully.
    /// </summary>
    bool IsLoaded { get; }

    /// <summary>
    /// Re-reads the underlying data and swaps it in atomically.
    /// </summary>
    Task Reload(CancellationToken ct = default);

    Task InsertOrUpdate(AnimeInfo[] anime);
}
