using System.ComponentModel;
using Aris.Moe.Anime.Grid.Core.Anime;

namespace Aris.Moe.Anime.Grid.Core.Grid;

/// <summary>
/// Limits an anime entry to a specific condition. Genre, tags, airing date, score, etc.
/// </summary>
public interface IAnimeRestriction
{
    public IAnimeRestrictionDefinition RestrictionDefinition { get; }
    public bool Matches(AnimeInfo animeInfo);
    public string Explain();
}

public interface IAnimeRestrictionDefinition
{
    public static abstract IAnimeRestrictionDefinition Instance { get; }
    public string Name { get; }
}

public interface IAnimeRestriction<TValue, TDefinition, out TSelf> : IAnimeRestriction
    where TSelf : IAnimeRestriction<TValue, TDefinition, TSelf>
    where TDefinition : IAnimeRestrictionDefinition
{
    public TValue Config { get; }

    IAnimeRestrictionDefinition IAnimeRestriction.RestrictionDefinition => TDefinition.Instance;

    static abstract TSelf Create(TValue value);
}

public interface IAnimeRestrictionDefinition<TSelf> : IAnimeRestrictionDefinition where TSelf : IAnimeRestrictionDefinition, new()
{
    static IAnimeRestrictionDefinition IAnimeRestrictionDefinition.Instance { get; } = new TSelf();
}