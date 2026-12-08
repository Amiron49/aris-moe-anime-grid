using Microsoft.EntityFrameworkCore;

namespace Aris.Moe.Anime.Grid.DataAccess.Sqlite;

public class SqliteGridDbContext : GridDbContext
{
    public SqliteGridDbContext(DbContextOptions<SqliteGridDbContext> options) : base(options)
    {
    }
}
