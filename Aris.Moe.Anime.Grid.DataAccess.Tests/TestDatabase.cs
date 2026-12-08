using Aris.Moe.Anime.Grid.Core;
using Aris.Moe.Anime.Grid.Core.Anime;
using Aris.Moe.Anime.Grid.Core.Grid;
using Aris.Moe.Anime.Grid.Core.Grid.Restriction;
using Aris.Moe.Anime.Grid.DataAccess.Sqlite;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;

namespace Aris.Moe.Anime.Grid.DataAccess.Tests;

/// <summary>
/// A fresh SQLite in-memory database with the repositories wired up.
/// </summary>
public sealed class TestDatabase : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly ServiceProvider _provider;

    public FakeTimeProvider Time { get; } = new(new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero));
    public IAnimeRepository Anime { get; } = Substitute.For<IAnimeRepository>();
    public Dictionary<int, AnimeInfo> KnownAnime { get; } = new();

    public TestDatabase()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        Anime.Get(Arg.Any<int>()).Returns(c => KnownAnime.GetValueOrDefault(c.Arg<int>()));

        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(Time);
        services.AddSingleton(Anime);
        services.AddAnimeRestrictionSerializers();
        services.AddGridDataAccess();
        services.AddDbContext<GridDbContext, SqliteGridDbContext>(o => o.UseSqlite(_connection));
        _provider = services.BuildServiceProvider();

        using var scope = _provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<GridDbContext>().Database.EnsureCreated();
    }

    /// <summary>
    /// A new scope, like a new HTTP request: repositories share nothing with earlier scopes except the database.
    /// </summary>
    public IServiceScope Scope() => _provider.CreateScope();

    public AnimeInfo AddAnime(int id, string? title = null)
    {
        var anime = new AnimeInfo
        {
            Id = id, Title = title ?? $"Anime {id}", Synonyms = [], Year = 2015, Format = Core.Anime.Format.TV, ImageUrl = "",
            Tags = ["magic"], Studios = [], Relations = []
        };
        KnownAnime[id] = anime;
        return anime;
    }

    public static GridDefinition SimpleGrid() => new(null,
        (new Tag("magic"), new ReleaseDecade(2010)),
        (new Core.Grid.Restriction.Format(Core.Anime.Format.TV), new BasedOn(SourceMaterial.Manga)));

    public void Dispose()
    {
        _provider.Dispose();
        _connection.Dispose();
    }
}
