using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Aris.Moe.Anime.Grid.Core.Grid;

namespace Aris.Moe.Anime.Grid.DataAccess.Models;

/// <summary>
/// Points to a grid that is only kept for a while: an admin's draft or a player's practice grid. Once
/// <see cref="ExpiresAt"/> has passed, the cleanup deletes the grid and every play of it (and this row with it). Keeping
/// a draft deletes only this row, so the grid stays.
/// </summary>
[Table("TemporaryGrids")]
public class DbTemporaryGrid
{
    [Key]
    public Guid GridDefinitionId { get; set; }

    [ForeignKey(nameof(GridDefinitionId))]
    public DbGridDefinition GridDefinition { get; set; } = null!;

    public TemporaryGridKind Kind { get; set; }

    /// <summary>
    /// The secret in a practice grid's link. Random and separate from the grid ID, so the link can't be guessed.
    /// </summary>
    public Guid Token { get; set; }

    /// <summary>
    /// The player who made it; null for an admin's draft. Not a foreign key: the row is gone within a day anyway.
    /// </summary>
    public Guid? OwnerId { get; set; }

    // UTC DateTime rather than DateTimeOffset: SQLite can compare and sort DateTime in queries, not DateTimeOffset.
    public DateTime CreatedAt { get; set; }

    public DateTime ExpiresAt { get; set; }
}
