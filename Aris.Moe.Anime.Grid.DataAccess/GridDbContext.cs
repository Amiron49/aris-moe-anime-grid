using Microsoft.EntityFrameworkCore;

using Aris.Moe.Anime.Grid.DataAccess.Models;

namespace Aris.Moe.Anime.Grid.DataAccess;

public abstract class GridDbContext : DbContext
{
    protected GridDbContext(DbContextOptions options) : base(options)
    {
    }

    public DbSet<DbAnimeInfo> Animes { get; set; } = null!;
    public DbSet<DbGridDefinition> GridDefinitions { get; set; } = null!;
    public DbSet<DbDailyChallenge> DailyChallenges { get; set; } = null!;
    public DbSet<DbAnimeGrid> AnimeGrids { get; set; } = null!;
    public DbSet<DbAnimeGridEntry> AnimeGridEntries { get; set; } = null!;
    public DbSet<DbAnimeGridOwner> AnimeGridOwners { get; set; } = null!;
    public DbSet<DbGuess> Guesses { get; set; } = null!;
    public DbSet<DbPlayer> Players { get; set; } = null!;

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

        modelBuilder.Entity<DbAnimeGrid>()
            .HasIndex(g => g.GridDefinitionId);

        modelBuilder.Entity<DbAnimeGridOwner>()
            .HasIndex(o => o.OwnerId);

        modelBuilder.Entity<DbPlayer>()
            .HasIndex(p => p.LastSeenAt);

        modelBuilder.Entity<DbAnimeGridOwner>()
            .HasOne(o => o.AnimeGrid)
            .WithOne(g => g.Owner)
            .HasForeignKey<DbAnimeGridOwner>(o => o.AnimeGridId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}