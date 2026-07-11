namespace Aris.Moe.Anime.Grid.Core.Anime;

public class Relation
{
    public required AnimeInfo Related { get; set; }
    public required RelationType RelationType { get; set; }
}