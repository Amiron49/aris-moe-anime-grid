namespace Aris.Moe.Anime.Grid.Core.Anime;

public class AnimeInfo
{
    public static readonly AnimeInfo UnresolveAbleAnime = new()
    {
        Id = -1,
        Title = "Unresolveable Anime",
        Synonyms = [],
        Year = 0,
        Format = Format.Unknown,
        ImageUrl = string.Empty,
        Score = null,
        Top = null,
        Tags = [],
        Studios = [],
        Relations = []
    };

    public required int Id { get; set; }

    /// <summary>
    /// MyAnimeList ID, if the anime is listed there. Used to match external data such as AniList popularity.
    /// </summary>
    public int? MalId { get; set; }

    /// <summary>
    /// AniList ID, if the anime is listed there. Used to match external data when there is no MyAnimeList ID.
    /// </summary>
    public int? AniListId { get; set; }

    public required string Title
    {
        get => _title;
        set
        {
            _title = value;
            _titleTraits = null;
        }
    }

    private string _title = string.Empty;
    private TitleTraits? _titleTraits;

    /// <summary>
    /// Facts about <see cref="Title"/> (the title shown in search) that title restrictions check. Worked out once.
    /// </summary>
    public TitleTraits TitleTraits => _titleTraits ??= Anime.TitleTraitsOf.Compute(_title);

    /// <summary>
    /// The official English title, if known. Only for display; restrictions use <see cref="Title"/>.
    /// </summary>
    public string? EnglishTitle { get; set; }

    /// <summary>
    /// The Japanese title, if known. Only for display; restrictions use <see cref="Title"/>.
    /// </summary>
    public string? JapaneseTitle { get; set; }

    public required string[] Synonyms { get; set; }
    public required int Year { get; set; }
    public required Format Format { get; set; }
    public required string ImageUrl { get; set; }
    public double? Score { get; set; }
    public int? Top { get; set; }

    /// <summary>
    /// How many anime databases list this anime. A rough signal of how well-known it is.
    /// </summary>
    public int SourceCount { get; set; }

    /// <summary>
    /// Rank in the AniList popularity list (1 = most popular), if the anime is in the currently loaded list.
    /// Kept in memory only and refreshed whenever the popularity list changes.
    /// </summary>
    public int? PopularityRank { get; set; }

    /// <summary>
    /// Whether a popularity list was loaded when <see cref="PopularityRank"/> was set. Without one, a null rank means
    /// "unknown", not "outside the list".
    /// </summary>
    public bool PopularityKnown { get; set; }
    public required string[] Tags { get; set; }
    public required string[] Studios { get; set; }

    /// <summary>
    /// Companies listed as producers (not the animation studio).
    /// </summary>
    public string[] Producers { get; set; } = [];

    public AiringSeason Season { get; set; }

    /// <summary>
    /// Whether it has finished airing. See <see cref="PlayablePool"/> for what this keeps out of grids.
    /// </summary>
    public AiringStatus Status { get; set; }

    /// <summary>
    /// Number of episodes, 0 when unknown.
    /// </summary>
    public int Episodes { get; set; }
    public required Relation[] Relations { get; set; }
}