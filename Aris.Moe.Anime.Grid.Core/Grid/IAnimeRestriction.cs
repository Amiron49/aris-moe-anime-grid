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
    public static virtual IAnimeRestrictionDefinition Instance => throw new NotImplementedException();
    public string Name { get; }
    public RestrictionValueType RestrictionValueType { get; }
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

public enum RestrictionValueType
{
    Range,
    Specific
}

public interface IRestrictionRangeValueProvider
{
    public IAnimeRestrictionDefinition RestrictionDefinition { get; }
    
    public IComparable GetValue(AnimeInfo animeInfo);
}


public interface IRestrictionSpecificValueProvider
{
    public IAnimeRestrictionDefinition RestrictionDefinition { get; }
    
    public IEnumerable<object> GetValue(AnimeInfo animeInfo);
}


public abstract class RestrictionRangeValueProvider<TRestrictionDefinition> : IRestrictionRangeValueProvider
    where TRestrictionDefinition : IAnimeRestrictionDefinition
{
    public IAnimeRestrictionDefinition RestrictionDefinition => TRestrictionDefinition.Instance;
    public abstract IComparable GetValue(AnimeInfo animeInfo);
}


public abstract class RestrictionSpecificValueProvider<TRestrictionDefinition> : IRestrictionSpecificValueProvider
    where TRestrictionDefinition : IAnimeRestrictionDefinition
{
    public IAnimeRestrictionDefinition RestrictionDefinition => TRestrictionDefinition.Instance;
    public abstract IEnumerable<object> GetValue(AnimeInfo animeInfo);
}
