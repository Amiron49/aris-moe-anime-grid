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

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>
    /// Every counted guess, right or wrong.
    /// </summary>
    public int GuessCount { get; set; }

    public bool GaveUp { get; set; }

    public DateTimeOffset? FinishedAt { get; set; }

    public virtual ICollection<DbAnimeGridEntry> Entries { get; set; } = new List<DbAnimeGridEntry>();

    public virtual ICollection<DbGuess> Guesses { get; set; } = new List<DbGuess>();

    public virtual DbAnimeGridOwner Owner { get; set; } = null!;
}
