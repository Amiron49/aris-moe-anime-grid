using Aris.Moe.Anime.Grid.Core.Anime;

namespace Aris.Moe.Anime.Grid.Core.Grid.Restriction;

public class Tag(string tag) : IAnimeRestriction<string, Tag.Definition, Tag>
{
    public string Config { get; } = tag;

    /// <summary>
    /// Tags that make poor puzzle rules: database bookkeeping ("japanese production", "sequel"), vague places and
    /// times ("earth", "present"), spelling variants of other tags, adult content, and plain source words that repeat
    /// <see cref="BasedOn"/>. Never used as <see cref="Tag"/> restrictions unless the configuration says otherwise.
    /// </summary>
    public static readonly string[] MetaTags =
    [
        // Bookkeeping
        "japanese production", "chinese production", "korean production", "sequel", "new", "tropes", "promotional",
        "short episodes", "shorts", "episodic", "plot continuity", "cgi", "cg animation", "cg-anime", "full cgi",
        "ed variety", "op variety", "talking is a free action", "adapted into japanese movie", "adapted into other media",
        "speculative fiction", "fictional location", "real-world location", "unknown",
        // Vague places and times
        "present", "place", "time", "earth", "asia", "japan", "past", "future",
        // Spelling variants (the other spelling stays)
        "sci fi", "science fiction", "science-fiction", "demons", "robots", "anthropomorphism", "school life",
        // Source words BasedOn already covers
        "manga", "novel", "light novel", "original",
        // Adult content
        "hentai", "adult audience only", "nudity", "sex", "borderline porn", "pornography"
    ];

    /// <summary>
    /// The default for excluded tags: the source tags and <see cref="MetaTags"/>.
    /// </summary>
    public static readonly string[] DefaultExcludedTags = [.. BasedOn.SourceTags, .. MetaTags];

    public bool Matches(AnimeInfo animeInfo) => animeInfo.Tags.Contains(Config, StringComparer.OrdinalIgnoreCase);

    public string Explain() => $"Tag: {Labels.TitleCase(Config)}";

    /// <summary>
    /// The tag's explanation from <see cref="TagHelp"/>, or a generic sentence for tags it doesn't know.
    /// </summary>
    public string Describe() => TagHelp.Find(Config) ?? $"Tagged '{Config.ToLowerInvariant()}' on anime databases.";

    public static Tag Create(string value) => new(value);

    public class Definition : IAnimeRestrictionDefinition<Definition>
    {
        public string Name => "Tag";
        public RestrictionValueType RestrictionValueType => RestrictionValueType.Specific;
        public RestrictionFamily Family => RestrictionFamily.Tag;
    }

    public class ValueProvider : RestrictionSpecificValueProvider<Definition>
    {
        public override IEnumerable<object> GetValue(AnimeInfo animeInfo)
        {
            return animeInfo.Tags;
        }
    }
}
