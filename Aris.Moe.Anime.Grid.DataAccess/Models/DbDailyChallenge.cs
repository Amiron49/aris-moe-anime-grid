using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Aris.Moe.Anime.Grid.DataAccess.Models;

[Table("DailyChallenges")]
public class DbDailyChallenge
{
    [Key]
    public DateOnly Date { get; set; }

    [Required]
    public Guid GridDefinitionId { get; set; }

    [ForeignKey(nameof(GridDefinitionId))]
    public DbGridDefinition GridDefinition { get; set; } = null!;
}
