using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Aris.Moe.Anime.Grid.DataAccess.Models;

/// <summary>
/// A setting an admin can change at runtime, stored as text.
/// </summary>
[Table("Settings")]
public class DbSetting
{
    [Key]
    [MaxLength(64)]
    public string Key { get; set; } = null!;

    [MaxLength(256)]
    public string? Value { get; set; }
}
