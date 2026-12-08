namespace Aris.Moe.Anime.Grid.DataAccess.OfflineAnimeDb;

public class OfflineAnimeOptions
{
    public string FilePath { get; set; } = "data/anime-offline-database.jsonl";

    /// <summary>
    /// How often to check for a new release of the anime-offline-database.
    /// </summary>
    public TimeSpan UpdateInterval { get; set; } = TimeSpan.FromDays(1);

    /// <summary>
    /// A downloaded file with fewer parseable entries than this is considered broken and discarded.
    /// </summary>
    public int MinimumEntries { get; set; } = 1000;

    /// <summary>
    /// Set to false to never download (for example in tests or when the file is provided externally).
    /// </summary>
    public bool AutoUpdate { get; set; } = true;
}
