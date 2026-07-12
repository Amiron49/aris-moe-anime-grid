using Aris.Moe.Anime.Grid.Core.Anime;

namespace Aris.Moe.Anime.Grid.Core.Grid.Restriction;

public class Score(int minScore) : IAnimeRestriction<int, Score.Definition, Score>
{
    public int Config { get; } = minScore;

    public bool Matches(AnimeInfo animeInfo) => animeInfo.Score >= Config;

    public string Explain() => $"Score >= {Config}";

    public static Score Create(int value) => new(value);

    public class Definition : IAnimeRestrictionDefinition<Definition>
    {
        public string Name => "Score";
    }
}
