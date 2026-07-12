using Microsoft.EntityFrameworkCore;

using Aris.Moe.Anime.Grid.DataAccess.Models;

namespace Aris.Moe.Anime.Grid.DataAccess;

public abstract class GridDbContext : DbContext
{
    protected GridDbContext(DbContextOptions options) : base(options)
    {
    }

    public DbSet<DbAnimeInfo> Animes { get; set; } = null!;
    public DbSet<DbRelation> Relations { get; set; } = null!;
    public DbSet<DbGenre> Genres { get; set; } = null!;
    public DbSet<DbTag> Tags { get; set; } = null!;
    public DbSet<DbStudio> Studios { get; set; } = null!;
    public DbSet<DbGridDefinition> GridDefinitions { get; set; } = null!;
    public DbSet<DbDailyChallenge> DailyChallenges { get; set; } = null!;
    public DbSet<DbAnimeGrid> AnimeGrids { get; set; } = null!;
    public DbSet<DbAnimeGridEntry> AnimeGridEntries { get; set; } = null!;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<DbRelation>()
            .HasOne(r => r.ParentAnime)
            .WithMany(a => a.Relations)
            .HasForeignKey(r => r.ParentAnimeId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<DbRelation>()
            .HasOne(r => r.RelatedAnime)
            .WithMany()
            .HasForeignKey(r => r.RelatedAnimeId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<DbAnimeInfo>()
            .HasMany(a => a.Genres)
            .WithMany(g => g.Animes);

        modelBuilder.Entity<DbAnimeInfo>()
            .HasMany(a => a.Tags)
            .WithMany(t => t.Animes);

        modelBuilder.Entity<DbAnimeInfo>()
            .HasOne(a => a.MainStudio)
            .WithMany(s => s.Animes)
            .HasForeignKey(a => a.MainStudioId)
            .OnDelete(DeleteBehavior.Restrict);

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
    }
}