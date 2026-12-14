using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Aris.Moe.Anime.Grid.DataAccess.Models;

/// <summary>
/// A Discord server with the bot, and where and what it posts there.
/// </summary>
[Table("DiscordGuilds")]
public class DbDiscordGuild
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.None)]
    public ulong GuildId { get; set; }

    /// <summary>
    /// Where the bot posts. Nothing is posted while this is null.
    /// </summary>
    public ulong? ChannelId { get; set; }

    public bool AnnounceEnabled { get; set; } = true;

    /// <summary>
    /// Pinged by the daily announcement, if set.
    /// </summary>
    public ulong? AnnounceRoleId { get; set; }

    /// <summary>
    /// Whether the announcement lists the puzzle's labels.
    /// </summary>
    public bool AnnounceLabels { get; set; } = true;

    public bool ResultsEnabled { get; set; } = true;

    /// <summary>
    /// Whether the bot posts community nerf votes (opened and closed) here. Off until a server manager opts in.
    /// </summary>
    public bool AnnounceVotes { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>
/// A Discord user linked to a player (anonymous or with an account). One Discord user has one player.
/// </summary>
[Table("DiscordLinks")]
public class DbDiscordLink
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.None)]
    public ulong DiscordUserId { get; set; }

    public Guid PlayerId { get; set; }

    [MaxLength(64)]
    public string Username { get; set; } = string.Empty;

    public DateTimeOffset LinkedAt { get; set; }
}

/// <summary>
/// A player wants their results posted in this server.
/// </summary>
[Table("DiscordAutoposts")]
public class DbDiscordAutopost
{
    public Guid PlayerId { get; set; }

    public ulong GuildId { get; set; }
}

public enum DiscordPostKind
{
    Announcement,
    Result,
    VoteOpened,
    VoteClosed
}

/// <summary>
/// A message waiting to be posted (or recently posted). Finishing a grid only writes rows here, so Discord being slow
/// or down never affects the game.
/// </summary>
[Table("DiscordOutbox")]
public class DbDiscordOutbox
{
    [Key]
    public Guid Id { get; set; }

    public DiscordPostKind Kind { get; set; }

    public ulong GuildId { get; set; }

    public ulong ChannelId { get; set; }

    /// <summary>
    /// Makes sure the same post isn't queued twice, for example "announce:2026-12-08".
    /// </summary>
    [MaxLength(128)]
    public string DedupKey { get; set; } = string.Empty;

    public string PayloadJson { get; set; } = "{}";

    public int Attempts { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset NextAttemptAt { get; set; }

    public DateTimeOffset? SentAt { get; set; }

    /// <summary>
    /// Set when the post was given up on.
    /// </summary>
    [MaxLength(256)]
    public string? Error { get; set; }
}
