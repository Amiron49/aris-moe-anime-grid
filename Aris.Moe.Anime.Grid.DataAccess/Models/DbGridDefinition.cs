using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Aris.Moe.Anime.Grid.DataAccess.Models;

[Table("Grids")]
public class DbGridDefinition
{
    [Key]
    public int Id { get; set; }

    [Required]
    public DateOnly CreatedAt { get; set; }

    [Required]
    public string ColumnsJson { get; set; } = null!;

    [Required]
    public string RowsJson { get; set; } = null!;
}
