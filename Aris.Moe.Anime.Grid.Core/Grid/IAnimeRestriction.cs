using Aris.Moe.Anime.Grid.Core.Anime;

namespace Aris.Moe.Anime.Grid.Core.Grid;

/// <summary>
/// Limits an anime entry to a specific condition. Genre, tags, airing date, score, etc.
/// </summary>
public interface IAnimeRestriction
{
    public IAnimeRestrictionDefinition Definition { get; }
    public bool Matches(AnimeInfo animeInfo);
}

public interface IAnimeRestrictionDefinition
{
    public string Name { get; }
}