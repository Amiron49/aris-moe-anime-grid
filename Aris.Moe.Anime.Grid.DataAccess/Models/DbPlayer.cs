using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Aris.Moe.Anime.Grid.DataAccess.Models;

/// <summary>
/// A player. The ID is the one in the player cookie, and the owner ID of their grids.
/// </summary>
[Table("Players")]
public class DbPlayer
{
    [Key]
    public Guid Id { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>
    /// Updated at most once a day.
    /// </summary>
    public DateTimeOffset LastSeenAt { get; set; }

    public bool IsAdmin { get; set; }

    [MaxLength(64)]
    public string? DisplayName { get; set; }
}
