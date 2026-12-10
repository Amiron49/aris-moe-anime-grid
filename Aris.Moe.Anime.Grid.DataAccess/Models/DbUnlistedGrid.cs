using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Aris.Moe.Anime.Grid.DataAccess.Models;

/// <summary>
/// A grid an admin made outside the daily schedule. Anyone with its link can play it; it never has a date, so its plays
/// stay out of the archive, stats, streaks and leaderboards.
/// </summary>
[Table("UnlistedGrids")]
public class DbUnlistedGrid
{
    [Key]
    public Guid GridDefinitionId { get; set; }

    [ForeignKey(nameof(GridDefinitionId))]
    public DbGridDefinition GridDefinition { get; set; } = null!;

    /// <summary>
    /// The secret in the grid's link. Random and separate from the grid ID, so the link can't be guessed.
    /// </summary>
    public Guid Token { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>
    /// An optional name, shown to players as the grid's title.
    /// </summary>
    [MaxLength(100)]
    public string? Name { get; set; }
}
