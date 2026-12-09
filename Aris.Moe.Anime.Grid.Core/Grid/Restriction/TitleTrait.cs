using Aris.Moe.Anime.Grid.Core.Anime;

namespace Aris.Moe.Anime.Grid.Core.Grid.Restriction;

/// <summary>
/// Something about the anime's main title (<see cref="AnimeInfo.Title"/>, usually romaji). Synonyms, English and Japanese
/// titles don't count, whichever title language the player picked.
/// </summary>
public class TitleTrait(TitleTraits trait) : IAnimeRestriction<TitleTraits, TitleTrait.Definition, TitleTrait>
{
    /// <summary>
    /// The traits new grids use.
    /// </summary>
    public static readonly TitleTraits[] Generated = [TitleTraits.HasNumber, TitleTraits.OneWord, TitleTraits.Honorific];

    private const string ShownTitle = " Judged on the main (romaji) title, whichever title language you picked.";

    public TitleTraits Config { get; } = trait;

    public bool Matches(AnimeInfo animeInfo) => Config != TitleTraits.None && animeInfo.TitleTraits.HasFlag(Config);

    public string Explain() => Config switch
    {
        TitleTraits.HasNumber => "Romaji title has a number",
        TitleTraits.OneWord => "One-word romaji title",
        TitleTraits.Honorific => "Romaji title has an honorific",
        _ => throw new ArgumentOutOfRangeException()
    };

    public string Describe() => Config switch
    {
        TitleTraits.HasNumber => "The title contains a digit or a roman numeral (II, III, IV …), like Mob Psycho 100 or Overlord II." + ShownTitle,
        TitleTraits.OneWord => "The title is a single word, like Naruto or Toradora!." + ShownTitle,
        TitleTraits.Honorific => "The title has -san, -kun, -chan, -sama, -senpai, -sensei or -dono, like Komi-san or Kaguya-sama." + ShownTitle,
        _ => throw new ArgumentOutOfRangeException()
    };

    public static TitleTrait Create(TitleTraits value) => new(value);

    public class Definition : IAnimeRestrictionDefinition<Definition>
    {
        public string Name => "TitleTrait";
        public RestrictionValueType RestrictionValueType => RestrictionValueType.Specific;
        public RestrictionFamily Family => RestrictionFamily.Title;
    }

    public class ValueProvider : RestrictionSpecificValueProvider<Definition>
    {
        public override IEnumerable<object> GetValue(AnimeInfo animeInfo) =>
            Generated.Where(t => animeInfo.TitleTraits.HasFlag(t)).Cast<object>();
    }
}
