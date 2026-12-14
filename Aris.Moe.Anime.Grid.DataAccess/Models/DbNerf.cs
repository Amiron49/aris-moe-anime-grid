using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Aris.Moe.Anime.Grid.Core.Nerfs;

namespace Aris.Moe.Anime.Grid.DataAccess.Models;

/// <summary>
/// An active nerf: one clue shows up less often in new grids. Set by a vote or directly by an admin.
/// </summary>
[Table("RestrictionNerfs")]
public class DbRestrictionNerf
{
    [Key]
    public Guid Id { get; set; }

    /// <summary>
    /// The clue's identity, for example "Tag:action drama". Unique.
    /// </summary>
    [MaxLength(256)]
    public string Identity { get; set; } = string.Empty;

    /// <summary>
    /// The clue's label when the nerf was made, for example "Tag: Action Drama".
    /// </summary>
    [MaxLength(256)]
    public string Label { get; set; } = string.Empty;

    /// <summary>
    /// The chance, 0 to 1, that the clue is left out of a generation. 1 is a ban.
    /// </summary>
    public double DropChance { get; set; }

    /// <summary>
    /// The vote that set it last, if any. Not a foreign key, so deleting a vote keeps its nerf.
    /// </summary>
    public Guid? VoteId { get; set; }

    public DateTime UpdatedAt { get; set; }
}

/// <summary>
/// A vote among signed-in players on how much to nerf one clue.
/// </summary>
[Table("NerfVotes")]
public class DbNerfVote
{
    [Key]
    public Guid Id { get; set; }

    [MaxLength(256)]
    public string Identity { get; set; } = string.Empty;

    [MaxLength(256)]
    public string Label { get; set; } = string.Empty;

    /// <summary>
    /// The clue's one-sentence description, shown with the vote.
    /// </summary>
    [MaxLength(512)]
    public string Description { get; set; } = string.Empty;

    /// <summary>
    /// The clue itself (<c>{ "type": ..., "value": ... }</c>), to count the anime it matches.
    /// </summary>
    public string RestrictionJson { get; set; } = "{}";

    // UTC DateTime rather than DateTimeOffset: SQLite can compare and sort DateTime in queries, not DateTimeOffset.
    public DateTime CreatedAt { get; set; }

    /// <summary>
    /// When the vote closes by itself. Null: only when an admin closes it.
    /// </summary>
    public DateTime? EndsAt { get; set; }

    public DateTime? ClosedAt { get; set; }

    /// <summary>
    /// The median vote, set on closing.
    /// </summary>
    public NerfLevel? Result { get; set; }

    /// <summary>
    /// Whether Discord servers that opted in get told about it.
    /// </summary>
    public bool Announce { get; set; }

    public List<DbNerfBallot> Ballots { get; set; } = [];
}

/// <summary>
/// One player's vote. A player can change it until the vote closes.
/// </summary>
[Table("NerfBallots")]
public class DbNerfBallot
{
    public Guid VoteId { get; set; }

    [ForeignKey(nameof(VoteId))]
    public DbNerfVote Vote { get; set; } = null!;

    public Guid PlayerId { get; set; }

    public NerfLevel Level { get; set; }

    public DateTime CastAt { get; set; }
}
