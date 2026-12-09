using Aris.Moe.Anime.Grid.Core.Anime;

namespace Aris.Moe.Anime.Grid.Core.Grid;

/// <summary>
/// Limits an anime entry to a specific condition. Genre, tags, airing date, score, etc.
/// </summary>
public interface IAnimeRestriction
{
    public IAnimeRestrictionDefinition RestrictionDefinition { get; }
    public bool Matches(AnimeInfo animeInfo);

    /// <summary>
    /// Short label shown on the grid, for example "Studio: MAPPA".
    /// </summary>
    public string Explain();

    /// <summary>
    /// One sentence explaining the restriction, shown in the "?" tooltip.
    /// </summary>
    public string Describe() => Explain();

    /// <summary>
    /// Identifies the restriction by type and value, for example "Tag:isekai". Two restrictions with the same identity
    /// match the same anime.
    /// </summary>
    public string Identity => $"{RestrictionDefinition.Name}:{Explain()}";
}

/// <summary>
/// Groups restrictions that are based on the same data. A grid contains at most one restriction of each limited family
/// so that it never pairs two near-identical rules (for example "Rated 8.0+" with "Top 250 rated").
/// </summary>
public enum RestrictionFamily
{
    Other,
    Rating,
    Popularity,
    Source,
    Time,
    Format,
    Studio,
    Tag,
    Season,
    Length,
    Producer,
    Title
}

public static class RestrictionFamilyExtensions
{
    /// <summary>
    /// Whether a grid may contain at most one restriction of this family.
    /// </summary>
    public static bool IsLimitedToOnePerGrid(this RestrictionFamily family) => family is
        RestrictionFamily.Rating or RestrictionFamily.Popularity or RestrictionFamily.Source or
        RestrictionFamily.Time or RestrictionFamily.Format or RestrictionFamily.Season or RestrictionFamily.Length or
        RestrictionFamily.Title;

    /// <summary>
    /// Whether two restrictions may not share a grid: two of the same limited family, or a rating clue together with a
    /// popularity clue ("Top 10 rated" with "Top 250 most popular" asks the same thing twice). The one exception is a
    /// rating clue with <see cref="Restriction.Unpopular"/>: "great, but few watched it" pulls the other way.
    /// </summary>
    public static bool Conflicts(IAnimeRestriction a, IAnimeRestriction b)
    {
        var fa = a.RestrictionDefinition.Family;
        var fb = b.RestrictionDefinition.Family;
        if (fa == fb)
            return fa.IsLimitedToOnePerGrid();

        if (fa is RestrictionFamily.Rating && fb is RestrictionFamily.Popularity)
            return b is not Restriction.Unpopular;
        if (fb is RestrictionFamily.Rating && fa is RestrictionFamily.Popularity)
            return a is not Restriction.Unpopular;

        return false;
    }
}

public interface IAnimeRestrictionDefinition
{
    public static virtual IAnimeRestrictionDefinition Instance => throw new NotImplementedException();
    public string Name { get; }
    public RestrictionValueType RestrictionValueType { get; }

    public RestrictionFamily Family => RestrictionFamily.Other;

    /// <summary>
    /// Whether the restriction is about when an anime aired. Search results hide the year on grids with such a
    /// restriction, since it would give the answer away.
    /// </summary>
    public bool IsDateRelated => false;
}

public interface IAnimeRestriction<TValue, TDefinition, out TSelf> : IAnimeRestriction
    where TSelf : IAnimeRestriction<TValue, TDefinition, TSelf>
    where TDefinition : IAnimeRestrictionDefinition
{
    public TValue Config { get; }

    IAnimeRestrictionDefinition IAnimeRestriction.RestrictionDefinition => TDefinition.Instance;

    string IAnimeRestriction.Identity =>
        $"{TDefinition.Instance.Name}:{Convert.ToString(Config, System.Globalization.CultureInfo.InvariantCulture)?.ToLowerInvariant()}";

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
