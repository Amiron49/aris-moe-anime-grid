using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Aris.Moe.Anime.Grid.DataAccess.Sqlite;

/// <summary>
/// For <c>dotnet ef</c>: migrations are generated from the model, so no database file is opened.
/// </summary>
public class SqliteGridDbContextFactory : IDesignTimeDbContextFactory<SqliteGridDbContext>
{
    public SqliteGridDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<SqliteGridDbContext>();
        optionsBuilder.UseSqlite("Data Source=design-time.db");
        optionsBuilder.UseIdentitySchema();
        return new SqliteGridDbContext(optionsBuilder.Options);
    }
}
