using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Aris.Moe.Anime.Grid.DataAccess.Models;

[Table("AnimeGridOwners")]
public class DbAnimeGridOwner
{
    [Key]
    public Guid AnimeGridId { get; set; }

    [Required]
    public Guid OwnerId { get; set; }

    [ForeignKey(nameof(AnimeGridId))]
    public virtual DbAnimeGrid AnimeGrid { get; set; } = null!;
}
