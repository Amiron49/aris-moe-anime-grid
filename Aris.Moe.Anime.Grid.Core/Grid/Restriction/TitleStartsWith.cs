using Aris.Moe.Anime.Grid.Core.Anime;

namespace Aris.Moe.Anime.Grid.Core.Grid.Restriction;

/// <summary>
/// The anime's main title (usually romaji, whatever title language the player picked) starts with a letter. Accents are ignored; "The" and "A" count.
/// </summary>
public class TitleStartsWith(string letter) : IAnimeRestriction<string, TitleStartsWith.Definition, TitleStartsWith>
{
    public string Config { get; } = letter.ToUpperInvariant();

    public bool Matches(AnimeInfo animeInfo) =>
        Config.Length == 1 && TitleTraitsOf.FirstLetter(animeInfo.Title) == Config[0];

    public string Explain() => $"Romaji title starts with {Config}";

    public string Describe() => $"The main (romaji) title starts with the letter {Config}, whichever title language you picked.";

    public static TitleStartsWith Create(string value) => new(value);

    public class Definition : IAnimeRestrictionDefinition<Definition>
    {
        public string Name => "TitleStartsWith";
        public RestrictionValueType RestrictionValueType => RestrictionValueType.Specific;
        public RestrictionFamily Family => RestrictionFamily.Title;
    }

    public class ValueProvider : RestrictionSpecificValueProvider<Definition>
    {
        public override IEnumerable<object> GetValue(AnimeInfo animeInfo)
        {
            if (TitleTraitsOf.FirstLetter(animeInfo.Title) is { } letter)
                yield return letter.ToString();
        }
    }
}
