using Aris.Moe.Anime.Grid.Core.Anime;

namespace Aris.Moe.Anime.Grid.Core.Grid.Restriction;

public class Top(int rank) : IAnimeRestriction<int, Top.Definition, Top>
{
    public int Config { get; } = rank;

    public bool Matches(AnimeInfo animeInfo) => animeInfo.Top <= Config;

    public string Explain() => $"Top {Config}";

    public static Top Create(int value) => new(value);

    public class Definition : IAnimeRestrictionDefinition<Definition>
    {
        public string Name => "Top";
    }
}
