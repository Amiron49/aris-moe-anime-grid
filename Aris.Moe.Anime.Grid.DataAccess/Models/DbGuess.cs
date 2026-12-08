using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Aris.Moe.Anime.Grid.DataAccess.Models;

/// <summary>
/// One counted guess, right or wrong.
/// </summary>
[Table("Guesses")]
public class DbGuess
{
    [Key]
    public long Id { get; set; }

    [Required]
    public Guid AnimeGridId { get; set; }

    [ForeignKey(nameof(AnimeGridId))]
    public virtual DbAnimeGrid AnimeGrid { get; set; } = null!;

    public int CellIndex { get; set; }

    public int AnimeId { get; set; }

    public bool IsCorrect { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
