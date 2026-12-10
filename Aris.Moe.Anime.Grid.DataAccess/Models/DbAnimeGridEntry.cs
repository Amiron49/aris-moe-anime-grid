using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Aris.Moe.Anime.Grid.DataAccess.Models;

[Table("AnimeGridEntries")]
public class DbAnimeGridEntry
{
    [Key]
    public int Id { get; set; }

    [Required]
    public Guid AnimeGridId { get; set; }

    [ForeignKey(nameof(AnimeGridId))]
    public virtual DbAnimeGrid AnimeGrid { get; set; } = null!;

    [Required]
    public int Index { get; set; }

    [Required]
    public int AnimeInfoId { get; set; }

    [ForeignKey(nameof(AnimeInfoId))]
    public virtual DbAnimeInfo AnimeInfo { get; set; } = null!;

    /// <summary>
    /// Our own rarity score (see ScoringOptions), fixed when the guess was accepted. Admins can recalculate it.
    /// </summary>
    public int CellScore { get; set; }
}
