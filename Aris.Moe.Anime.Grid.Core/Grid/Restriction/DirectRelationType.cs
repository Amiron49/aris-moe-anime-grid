using Aris.Moe.Anime.Grid.Core.Anime;

namespace Aris.Moe.Anime.Grid.Core.Grid.Restriction;

public class DirectRelationType(Source source) : IAnimeRestriction<Source, DirectRelationType.Definition, DirectRelationType>
{
    public Source Config { get; } = source;

    public bool Matches(AnimeInfo animeInfo) => animeInfo.Source == Config;

    public static DirectRelationType Create(Source value) => new(value);

    public class Definition : IAnimeRestrictionDefinition<Definition>
    {
        public string Name => "DirectRelationType";
    }
}
