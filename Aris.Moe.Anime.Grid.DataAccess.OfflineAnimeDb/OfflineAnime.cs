using System.Text.Json.Serialization;

namespace Aris.Moe.Anime.Grid.DataAccess.OfflineAnimeDb;

public class OfflineAnime
{
    /// <summary>
    /// Source Url
    /// </summary>
    public required string[] Sources { get; set; }
    public required string Title { get; set; }
    
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public required AnimeType Type { get; set; }
    
    public required int Episodes { get; set; }
    
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public required AnimeStatus Status { get; set; }
    
    public required AnimeSeason AnimeSeason { get; set; }
    
    public required string Picture { get; set; }
    public required string Thumbnail { get; set; }
    
    public required string[] Synonyms { get; set; }
    public required string[] Studios { get; set; }
    public required string[] Producers { get; set; }
    /// <summary>
    /// Source Url to the related anime. See also <see cref="Sources"/>
    /// </summary>
    public required string[] RelatedAnime { get; set; }
    public required string[] Tags { get; set; }
    
    public OfflineScore? Score { get; set; }
    
    public Duration? Duration { get; set; }
}

public class OfflineScore
{
    public double? ArithmeticGeometricMean { get; set; }
    public double? ArithmeticMean { get; set; }
    public double? WeightedMean { get; set; }
}

public class AnimeSeason
{
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public required Season Season { get; set; }
    
    public int? Year { get; set; }
}

public class Duration
{
    public required int Value { get; set; }
    public required string Unit { get; set; }
}

public enum AnimeType
{
    TV,
    MOVIE,
    OVA,
    ONA,
    SPECIAL,
    UNKNOWN
}

public enum AnimeStatus
{
    FINISHED,
    ONGOING,
    UPCOMING,
    UNKNOWN
}

public enum Season
{
    SPRING,
    SUMMER,
    FALL,
    WINTER,
    UNDEFINED
}
