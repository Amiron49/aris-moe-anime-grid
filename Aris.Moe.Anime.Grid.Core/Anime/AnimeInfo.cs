namespace Aris.Moe.Anime.Grid.Core.Anime;

public class AnimeInfo
{
    public static readonly AnimeInfo UnresolveAbleAnime = new()
    {
        Id = -1,
        TitleRomanji = "Unresolveable Anime",
        TitleEnglish = "Unresolveable Anime",
        TitleUserPreferred = "Unresolveable Anime",
        TitleSynonyms = [],
        Year = 0,
        Format = Format.Other,
        Source = Source.Other,
        ImageUrl = string.Empty,
        Genres = [],
        Tags = [],
        Score = 0,
        Popularity = 0,
        MainStudio = "Unknown",
        Relations = []
    };

    public required int Id { get; set; }
    public required string TitleRomanji { get; set; }
    public required string TitleEnglish { get; set; }
    public required string TitleUserPreferred { get; set; }
    public required string[] TitleSynonyms { get; set; }
    public required int Year { get; set; }
    public required Format Format { get; set; }
    public required Source Source { get; set; }
    public required string ImageUrl { get; set; }
    public required string[] Genres { get; set; }
    public required string[] Tags { get; set; }
    public required int Score { get; set; }
    public required int Popularity { get; set; }
    public required string MainStudio { get; set; }
    public required Relation[] Relations { get; set; }
}