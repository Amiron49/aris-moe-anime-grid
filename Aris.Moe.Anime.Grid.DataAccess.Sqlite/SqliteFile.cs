using System.Data.Common;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Aris.Moe.Anime.Grid.DataAccess.Sqlite;

/// <summary>
/// The production database is one SQLite file, backed up continuously by Litestream. These settings follow
/// Litestream's advice: WAL journal (needed by Litestream, and lets readers work during a write), a 5 second busy
/// timeout so a write waits for Litestream's checkpoint instead of failing, and NORMAL sync, which is safe with WAL.
/// </summary>
public static class SqliteFile
{
    public static string ConnectionString(string path) =>
        new SqliteConnectionStringBuilder { DataSource = path, Cache = SqliteCacheMode.Private, Pooling = true }.ToString();

    public static DbContextOptionsBuilder UseSqliteFile(this DbContextOptionsBuilder options, string connectionString) =>
        options.UseSqlite(connectionString).AddInterceptors(new PragmaInterceptor());

    /// <summary>
    /// Switches the file to WAL. The journal mode is stored in the file, so this only needs to run once at startup.
    /// </summary>
    public static void UseWal(this DbContext db) => db.Database.ExecuteSqlRaw("PRAGMA journal_mode = WAL;");

    /// <summary>
    /// Per-connection settings, applied every time a connection is opened (pooled connections included).
    /// </summary>
    private sealed class PragmaInterceptor : DbConnectionInterceptor
    {
        private const string Pragmas = "PRAGMA busy_timeout = 5000; PRAGMA synchronous = NORMAL; PRAGMA foreign_keys = ON;";

        public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
        {
            using var command = connection.CreateCommand();
            command.CommandText = Pragmas;
            command.ExecuteNonQuery();
        }

        public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = Pragmas;
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
    }
}
