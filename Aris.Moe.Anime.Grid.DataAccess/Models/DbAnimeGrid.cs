using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Aris.Moe.Anime.Grid.DataAccess.Models;

[Table("AnimeGrids")]
public class DbAnimeGrid
{
    [Key]
    public Guid Id { get; set; }

    [Required]
    public Guid GridDefinitionId { get; set; }

    [ForeignKey(nameof(GridDefinitionId))]
    public virtual DbGridDefinition GridDefinition { get; set; } = null!;

    public virtual ICollection<DbAnimeGridEntry> Entries { get; set; } = new List<DbAnimeGridEntry>();

    public virtual DbAnimeGridOwner Owner { get; set; } = null!;
}
