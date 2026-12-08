namespace Aris.Moe.Anime.Grid.DataAccess.AniList;

public class AniListOptions
{
    /// <summary>
    /// Set to false to never contact AniList (tests, offline development). Scoring then uses the local estimate.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// AniList GraphQL endpoint.
    /// </summary>
    public string Endpoint { get; set; } = "https://graphql.anilist.co";

    /// <summary>
    /// How many of the most popular anime to fetch.
    /// </summary>
    public int TopCount { get; set; } = 500;

    /// <summary>
    /// Page size per request. AniList allows at most 50.
    /// </summary>
    public int PageSize { get; set; } = 50;

    /// <summary>
    /// How often the popularity list is refreshed.
    /// </summary>
    public TimeSpan RefreshInterval { get; set; } = TimeSpan.FromDays(7);

    /// <summary>
    /// How long to wait before retrying after a failed refresh.
    /// </summary>
    public TimeSpan RetryInterval { get; set; } = TimeSpan.FromHours(1);

    /// <summary>
    /// Pause between two page requests. 3 seconds keeps us at 20 requests per minute, below AniList's limit
    /// (90 per minute normally, 30 while degraded).
    /// </summary>
    public TimeSpan DelayBetweenRequests { get; set; } = TimeSpan.FromSeconds(3);

    /// <summary>
    /// How often a single page is attempted before the whole refresh is given up.
    /// </summary>
    public int MaxAttemptsPerPage { get; set; } = 3;

    /// <summary>
    /// Upper bound for waiting on a Retry-After header.
    /// </summary>
    public TimeSpan MaxRetryAfter { get; set; } = TimeSpan.FromMinutes(2);

    /// <summary>
    /// Short-lived cache so restarts don't refetch. Overwritten on every refresh and ignored once older than
    /// <see cref="CacheMaxAge"/>. Set to an empty string to disable.
    /// </summary>
    public string CacheFilePath { get; set; } = "data/anilist-top500.json";

    /// <summary>
    /// A cache file older than this is ignored. AniList's terms only allow short-lived caching.
    /// </summary>
    public TimeSpan CacheMaxAge { get; set; } = TimeSpan.FromDays(7);

    /// <summary>
    /// Whether single popularity lookups for anime outside the top list are made.
    /// </summary>
    public bool EnableLookups { get; set; } = true;

    /// <summary>
    /// How long a single lookup result is kept in memory.
    /// </summary>
    public TimeSpan LookupCacheDuration { get; set; } = TimeSpan.FromDays(7);

    /// <summary>
    /// Maximum number of single lookup results kept in memory.
    /// </summary>
    public int LookupCacheSize { get; set; } = 5000;

    /// <summary>
    /// A single lookup gives up (and the caller falls back to an estimate) rather than wait longer than this for the
    /// rate limiter.
    /// </summary>
    public TimeSpan MaxLookupWait { get; set; } = TimeSpan.FromSeconds(4);
}
