using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Aris.Moe.Anime.Grid.Core.Anime;

namespace Aris.Moe.Anime.Grid.DataAccess.Models;

[Table("AnimeRelations")]
public class DbRelation
{
    [Key]
    public int Id { get; set; }

    public int ParentAnimeId { get; set; }
    
    [ForeignKey(nameof(ParentAnimeId))]
    public virtual DbAnimeInfo ParentAnime { get; set; } = null!;

    public int RelatedAnimeId { get; set; }
    
    [ForeignKey(nameof(RelatedAnimeId))]
    public virtual DbAnimeInfo RelatedAnime { get; set; } = null!;

    public RelationType RelationType { get; set; }
}
