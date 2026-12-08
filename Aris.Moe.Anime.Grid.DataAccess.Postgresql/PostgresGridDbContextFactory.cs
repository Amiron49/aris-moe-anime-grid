using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Aris.Moe.Anime.Grid.DataAccess.Postgresql;

public class PostgresGridDbContextFactory : IDesignTimeDbContextFactory<PostgresGridDbContext>
{
    public PostgresGridDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<PostgresGridDbContext>();
        
        optionsBuilder.UseNpgsql();
        optionsBuilder.UseIdentitySchema();

        return new PostgresGridDbContext(optionsBuilder.Options);
    }
}
