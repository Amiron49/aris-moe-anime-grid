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

    [Required]
    public string TitleRomanji { get; set; } = null!;

    [Required]
    public string TitleEnglish { get; set; } = null!;

    [Required]
    public string TitleUserPreferred { get; set; } = null!;

    public string[] TitleSynonyms { get; set; } = [];

    public int Year { get; set; }

    public Format Format { get; set; }

    public Source Source { get; set; }

    [Required]
    public string ImageUrl { get; set; } = null!;

    public virtual ICollection<DbGenre> Genres { get; set; } = new List<DbGenre>();

    public virtual ICollection<DbTag> Tags { get; set; } = new List<DbTag>();

    public int Score { get; set; }

    public int Popularity { get; set; }

    public int MainStudioId { get; set; }

    [ForeignKey(nameof(MainStudioId))]
    public virtual DbStudio MainStudio { get; set; } = null!;

    public virtual ICollection<DbRelation> Relations { get; set; } = new List<DbRelation>();
}
