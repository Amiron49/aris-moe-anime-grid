using Aris.Moe.Anime.Grid.Core.Anime;

namespace Aris.Moe.Anime.Grid.Core.Grid.Restriction;

public class Format(Anime.Format format) : IAnimeRestriction<Anime.Format, Format.Definition, Format>
{
    public Anime.Format Config { get; } = format;

    public bool Matches(AnimeInfo animeInfo) => animeInfo.Format == Config;

    public string Explain() => Config switch {
        Anime.Format.Unknown => throw new NotSupportedException(),
        Anime.Format.TV => "TV",
        Anime.Format.Movie => "Movie",
        Anime.Format.Ova => "OVA",
        Anime.Format.Ona => "ONA",
        Anime.Format.Special => "Special",
        _ => throw new ArgumentOutOfRangeException()
    };

    public static Format Create(Anime.Format value) => new(value);

    public class Definition : IAnimeRestrictionDefinition<Definition>
    {
        public string Name => "Format";
        public RestrictionValueType RestrictionValueType => RestrictionValueType.Specific;
    }

    public class ValueProvider : RestrictionSpecificValueProvider<Definition>
    {
        public override IEnumerable<object> GetValue(AnimeInfo animeInfo)
        {
            return [animeInfo.Format];
        }
    }
}
