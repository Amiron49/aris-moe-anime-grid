using Aris.Moe.Anime.Grid.Core.Anime;

namespace Aris.Moe.Anime.Grid.Core;

public interface IAnimeRepository
{
    /// <summary>
    /// All anime that can be part of a grid (see <see cref="Anime.PlayablePool"/>): the pool for generation, search and
    /// match counts. The returned array is replaced (never mutated) when the data is reloaded or the pool changes, so
    /// callers can use reference equality to detect that.
    /// </summary>
    Task<AnimeInfo[]> GetAll();

    /// <summary>
    /// Looks up a single anime by its stable <see cref="AnimeInfo.Id"/>, including anime outside the playable pool.
    /// </summary>
    Task<AnimeInfo?> Get(int id);

    /// <summary>
    /// Every known anime, playable or not (unaired and fresh shows included). For admin tools; players only ever see
    /// <see cref="GetAll"/>.
    /// </summary>
    Task<AnimeInfo[]> GetEverything() => GetAll();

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
