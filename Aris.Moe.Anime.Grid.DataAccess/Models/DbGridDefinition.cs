using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Aris.Moe.Anime.Grid.DataAccess.Models;

[Table("Grids")]
public class DbGridDefinition
{
    [Key]
    public Guid Id { get; set; }

    public DateOnly? CreatedAt { get; set; }

    [Required]
    public string ColumnsJson { get; set; } = null!;

    [Required]
    public string RowsJson { get; set; } = null!;
}
