using Microsoft.EntityFrameworkCore;

namespace Aris.Moe.Anime.Grid.DataAccess.Postgresql;

public class PostgresGridDbContext : GridDbContext
{
    public PostgresGridDbContext(DbContextOptions<PostgresGridDbContext> options) : base(options)
    {
    }
}
