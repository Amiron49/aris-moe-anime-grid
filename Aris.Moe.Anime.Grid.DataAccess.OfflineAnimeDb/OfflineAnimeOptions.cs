namespace Aris.Moe.Anime.Grid.DataAccess.OfflineAnimeDb;

public class OfflineAnimeOptions
{
    public string FilePath { get; set; } = "data/anime-offline-database.jsonl";

    /// <summary>
    /// The GitHub repository (owner/name) whose latest release is downloaded. manami-project/anime-offline-database was
    /// archived on 2026-07-04; cedya77 continues it with the same file, schema and license.
    /// </summary>
    public string Repository { get; set; } = "cedya77/anime-offline-database";

    /// <summary>
    /// When the latest release is older than this, the source has probably stopped publishing: an alert says so, and
    /// the data stays in use.
    /// </summary>
    public TimeSpan StaleAfter { get; set; } = TimeSpan.FromDays(21);

    /// <summary>
    /// How often to check for a new release of the anime-offline-database.
    /// </summary>
    public TimeSpan UpdateInterval { get; set; } = TimeSpan.FromDays(1);

    /// <summary>
    /// A downloaded file with fewer anime than this is considered broken and discarded. A release has about 30,000.
    /// </summary>
    public int MinimumEntries { get; set; } = 10_000;

    /// <summary>
    /// A downloaded file with fewer anime than this share of the ones in use is considered broken and discarded, so a
    /// release that lost a large part of the database never replaces a good one.
    /// </summary>
    public double MinimumRatio { get; set; } = 0.9;

    /// <summary>
    /// Set to false to never download (for example in tests or when the file is provided externally).
    /// </summary>
    public bool AutoUpdate { get; set; } = true;
}
