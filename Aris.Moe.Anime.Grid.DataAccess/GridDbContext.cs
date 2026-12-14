using Aris.Moe.Anime.Grid.DataAccess.Models;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Aris.Moe.Anime.Grid.DataAccess;

/// <summary>
/// The game data plus the ASP.NET Identity tables for accounts. Passkeys need Identity schema version 3, which Identity
/// reads from <c>IdentityOptions.Stores.SchemaVersion</c> in the application's services (see
/// <see cref="IdentitySchema"/> for contexts created without them). Also holds the ASP.NET Data Protection keys that
/// encrypt the player cookie, so they survive restarts and redeploys.
/// </summary>
public abstract class GridDbContext : IdentityUserContext<DbAccount, Guid>, IDataProtectionKeyContext
{
    protected GridDbContext(DbContextOptions options) : base(options)
    {
    }

    public DbSet<DbAnimeInfo> Animes { get; set; } = null!;
    public DbSet<DbGridDefinition> GridDefinitions { get; set; } = null!;
    public DbSet<DbDailyChallenge> DailyChallenges { get; set; } = null!;
    public DbSet<DbUnlistedGrid> UnlistedGrids { get; set; } = null!;
    public DbSet<DbTemporaryGrid> TemporaryGrids { get; set; } = null!;
    public DbSet<DbAnimeGrid> AnimeGrids { get; set; } = null!;
    public DbSet<DbAnimeGridEntry> AnimeGridEntries { get; set; } = null!;
    public DbSet<DbAnimeGridOwner> AnimeGridOwners { get; set; } = null!;
    public DbSet<DbGuess> Guesses { get; set; } = null!;
    public DbSet<DbPlayer> Players { get; set; } = null!;
    public DbSet<DbDiscordGuild> DiscordGuilds { get; set; } = null!;
    public DbSet<DbDiscordLink> DiscordLinks { get; set; } = null!;
    public DbSet<DbDiscordAutopost> DiscordAutoposts { get; set; } = null!;
    public DbSet<DbDiscordOutbox> DiscordOutbox { get; set; } = null!;
    public DbSet<DataProtectionKey> DataProtectionKeys { get; set; } = null!;
    public DbSet<DbSetting> Settings { get; set; } = null!;
    public DbSet<DbRestrictionNerf> RestrictionNerfs { get; set; } = null!;
    public DbSet<DbNerfVote> NerfVotes { get; set; } = null!;
    public DbSet<DbNerfBallot> NerfBallots { get; set; } = null!;

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);
        // Discord IDs (snowflakes) fit in a signed 64-bit integer, which every database supports.
        configurationBuilder.Properties<ulong>().HaveConversion<long>();
        configurationBuilder.Properties<ulong?>().HaveConversion<long?>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<DbAnimeGridEntry>()
            .HasOne(e => e.AnimeGrid)
            .WithMany(g => g.Entries)
            .HasForeignKey(e => e.AnimeGridId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<DbAnimeGridEntry>()
            .HasOne(e => e.AnimeInfo)
            .WithMany()
            .HasForeignKey(e => e.AnimeInfoId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<DbGuess>()
            .HasOne(g => g.AnimeGrid)
            .WithMany(g => g.Guesses)
            .HasForeignKey(g => g.AnimeGridId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<DbGuess>()
            .HasIndex(g => g.AnimeGridId);

        modelBuilder.Entity<DbDailyChallenge>()
            .HasIndex(c => c.GridDefinitionId)
            .IsUnique();

        modelBuilder.Entity<DbUnlistedGrid>()
            .HasIndex(u => u.Token)
            .IsUnique();

        modelBuilder.Entity<DbTemporaryGrid>().HasIndex(t => t.Token).IsUnique();
        modelBuilder.Entity<DbTemporaryGrid>().HasIndex(t => t.ExpiresAt);
        modelBuilder.Entity<DbTemporaryGrid>().HasIndex(t => new { t.OwnerId, t.Kind });
        modelBuilder.Entity<DbTemporaryGrid>().Property(t => t.Kind).HasConversion<string>().HasMaxLength(16);
        modelBuilder.Entity<DbTemporaryGrid>()
            .HasOne(t => t.GridDefinition)
            .WithMany()
            .HasForeignKey(t => t.GridDefinitionId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<DbAnimeGrid>()
            .HasIndex(g => g.GridDefinitionId);

        modelBuilder.Entity<DbAnimeGridOwner>()
            .HasIndex(o => o.OwnerId);

        modelBuilder.Entity<DbPlayer>()
            .HasIndex(p => p.LastSeenAt);

        modelBuilder.Entity<DbPlayer>()
            .HasIndex(p => p.DisplayName);

        modelBuilder.Entity<DbDiscordLink>().HasIndex(l => l.PlayerId);
        modelBuilder.Entity<DbDiscordAutopost>().HasKey(a => new { a.PlayerId, a.GuildId });
        modelBuilder.Entity<DbDiscordAutopost>().HasIndex(a => a.GuildId);
        modelBuilder.Entity<DbDiscordOutbox>().HasIndex(o => o.DedupKey).IsUnique();
        modelBuilder.Entity<DbDiscordOutbox>().HasIndex(o => o.SentAt);
        modelBuilder.Entity<DbDiscordOutbox>().Property(o => o.Kind).HasConversion<string>().HasMaxLength(16);

        modelBuilder.Entity<DbRestrictionNerf>().HasIndex(n => n.Identity).IsUnique();
        modelBuilder.Entity<DbNerfVote>().HasIndex(v => v.ClosedAt);
        modelBuilder.Entity<DbNerfVote>().Property(v => v.Result).HasConversion<string>().HasMaxLength(16);
        modelBuilder.Entity<DbNerfBallot>().HasKey(b => new { b.VoteId, b.PlayerId });
        modelBuilder.Entity<DbNerfBallot>().HasIndex(b => b.PlayerId);
        modelBuilder.Entity<DbNerfBallot>().Property(b => b.Level).HasConversion<string>().HasMaxLength(16);
        modelBuilder.Entity<DbNerfBallot>()
            .HasOne(b => b.Vote)
            .WithMany(v => v.Ballots)
            .HasForeignKey(b => b.VoteId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<DbAccount>().ToTable("Accounts");
        modelBuilder.Entity<IdentityUserLogin<Guid>>().ToTable("ExternalLogins");
        modelBuilder.Entity<IdentityUserPasskey<Guid>>().ToTable("Passkeys");
        modelBuilder.Entity<IdentityUserClaim<Guid>>().ToTable("AccountClaims");
        modelBuilder.Entity<IdentityUserToken<Guid>>().ToTable("AccountTokens");

        modelBuilder.Entity<DbAnimeGridOwner>()
            .HasOne(o => o.AnimeGrid)
            .WithOne(g => g.Owner)
            .HasForeignKey<DbAnimeGridOwner>(o => o.AnimeGridId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}