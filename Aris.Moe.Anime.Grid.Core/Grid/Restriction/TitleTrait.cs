using Aris.Moe.Anime.Grid.Core.Anime;

namespace Aris.Moe.Anime.Grid.Core.Grid.Restriction;

/// <summary>
/// Something about the anime's main title, the one shown in search. Synonyms and translations don't count.
/// </summary>
public class TitleTrait(TitleTraits trait) : IAnimeRestriction<TitleTraits, TitleTrait.Definition, TitleTrait>
{
    /// <summary>
    /// The traits new grids use.
    /// </summary>
    public static readonly TitleTraits[] Generated = [TitleTraits.HasNumber, TitleTraits.OneWord, TitleTraits.Honorific];

    private const string ShownTitle = " Judged on the title shown in search.";

    public TitleTraits Config { get; } = trait;

    public bool Matches(AnimeInfo animeInfo) => Config != TitleTraits.None && animeInfo.TitleTraits.HasFlag(Config);

    public string Explain() => Config switch
    {
        TitleTraits.HasNumber => "Title has a number",
        TitleTraits.OneWord => "One-word title",
        TitleTraits.Honorific => "Title has an honorific",
        _ => throw new ArgumentOutOfRangeException()
    };

    public string Describe() => Config switch
    {
        TitleTraits.HasNumber => "The title contains a digit or a roman numeral (II, III, IV …), like Mob Psycho 100 or Overlord II." + ShownTitle,
        TitleTraits.OneWord => "The title is a single word, like Naruto or Toradora!." + ShownTitle,
        TitleTraits.Honorific => "The title has -san, -kun, -chan, -sama, -senpai, -sensei or -dono, like Komi-san or Kaguya-sama. Senpai and Sensei also count as words of their own, like Bunny Girl Senpai." + ShownTitle,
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
