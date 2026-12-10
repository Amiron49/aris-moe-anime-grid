using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Aris.Moe.Anime.Grid.DataAccess.Models;

/// <summary>
/// A grid an admin made outside the daily schedule, playable only through its link.
/// </summary>
[Table("CustomGrids")]
public class DbCustomGrid
{
    [Key]
    public Guid GridDefinitionId { get; set; }

    [ForeignKey(nameof(GridDefinitionId))]
    public DbGridDefinition GridDefinition { get; set; } = null!;

    [MaxLength(CustomGridLimits.MaxNameLength)]
    public string? Name { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

public static class CustomGridLimits
{
    public const int MaxNameLength = 80;
}
