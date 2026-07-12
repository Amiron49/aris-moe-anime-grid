namespace Aris.Moe.Anime.Grid.Core.Anime;

public class AnimeInfo
{
    public static readonly AnimeInfo UnresolveAbleAnime = new()
    {
        Id = -1,
        Title = "Unresolveable Anime",
        Synonyms = [],
        Year = 0,
        Format = Format.Unknown,
        ImageUrl = string.Empty,
        Score = null,
        Top = null,
        Tags = [],
        Studios = [],
        Relations = []
    };

    public required int Id { get; set; }
    public required string Title { get; set; }
    public required string[] Synonyms { get; set; }
    public required int Year { get; set; }
    public required Format Format { get; set; }
    public required string ImageUrl { get; set; }
    public double? Score { get; set; }
    public int? Top { get; set; }
    public required string[] Tags { get; set; }
    public required string[] Studios { get; set; }
    public required Relation[] Relations { get; set; }
}