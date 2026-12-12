using Fdd.Core.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Mcp.Tests;

/// <summary>
/// Runs the tests on a database server instead of SQLite when one of these holds a connection string to the server,
/// without a database name:
///   FDD_TEST_SQLSERVER  e.g. Server=(localdb)\MSSQLLocalDB;Trusted_Connection=True;TrustServerCertificate=True
///   FDD_TEST_POSTGRES   e.g. Host=localhost;Username=postgres;Password=postgres
/// Each test host then creates its own database and removes it at the end. Without them: a SQLite file.
/// </summary>
internal static class TestDatabase
{
    /// <summary>A new database: on the test server, or a SQLite file in the temp folder.</summary>
    public static DatabaseSettings New(string folder)
    {
        var name = $"fdd_test_{Guid.NewGuid():N}";
        if (Environment.GetEnvironmentVariable("FDD_TEST_SQLSERVER") is { Length: > 0 } sql)
            return new DatabaseSettings(DatabaseProvider.SqlServer, $"{sql.TrimEnd(';')};Database={name}");
        if (Environment.GetEnvironmentVariable("FDD_TEST_POSTGRES") is { Length: > 0 } pg)
            return new DatabaseSettings(DatabaseProvider.Postgres, $"{pg.TrimEnd(';')};Database={name}");
        return new DatabaseSettings(DatabaseProvider.Sqlite, Path.Combine(Path.GetTempPath(), folder, name + ".db"));
    }

    /// <summary>The command-line switches that name this database, as a server is started with.</summary>
    public static string[] Arguments(DatabaseSettings database) =>
        ["--db-provider", database.ProviderName, "--db", database.Database];

    /// <summary>Removes a test database: drops it on a server, deletes the files of a SQLite one.</summary>
    public static async Task Remove(DatabaseSettings database)
    {
        if (!database.IsSqlite)
        {
            Microsoft.Data.SqlClient.SqlConnection.ClearAllPools();
            Npgsql.NpgsqlConnection.ClearAllPools();
            var options = new DbContextOptionsBuilder<FddDbContext>().UseFddDatabase(database).Options;
            await using var db = new FddDbContext(options, TimeProvider.System);
            await db.Database.EnsureDeletedAsync(CancellationToken.None);
            return;
        }

        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { database.Database, database.Database + "-wal", database.Database + "-shm" })
        {
            try
            {
                File.Delete(file);
            }
            catch (IOException)
            {
                // Still held by the OS for a moment; the temp folder is cleaned up eventually.
            }
        }
    }
}
