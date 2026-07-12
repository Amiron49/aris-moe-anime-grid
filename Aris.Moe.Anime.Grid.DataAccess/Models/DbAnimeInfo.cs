using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Aris.Moe.Anime.Grid.Core.Anime;

namespace Aris.Moe.Anime.Grid.DataAccess.Models;

[Table("Animes")]
public class DbAnimeInfo
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.None)]
    public int Id { get; set; }
}
