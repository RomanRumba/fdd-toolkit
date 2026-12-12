using Fdd.Core.Persistence;

namespace Fdd.Core.Tests;

/// <summary>
/// Runs the tests on a database server instead of SQLite when one of these holds a connection string to the server,
/// without a database name:
///   FDD_TEST_SQLSERVER  e.g. Server=(localdb)\MSSQLLocalDB;Trusted_Connection=True;TrustServerCertificate=True
///   FDD_TEST_POSTGRES   e.g. Host=localhost;Username=postgres;Password=postgres
/// Each test host then creates its own database and deletes it at the end.
/// </summary>
internal static class TestDatabase
{
    /// <summary>A new, unique database on the test server, or null for SQLite.</summary>
    public static DatabaseSettings? NewServerDatabase()
    {
        var name = $"fdd_test_{Guid.NewGuid():N}";
        if (Environment.GetEnvironmentVariable("FDD_TEST_SQLSERVER") is { Length: > 0 } sql)
            return new DatabaseSettings(DatabaseProvider.SqlServer, $"{sql.TrimEnd(';')};Database={name}");
        if (Environment.GetEnvironmentVariable("FDD_TEST_POSTGRES") is { Length: > 0 } pg)
            return new DatabaseSettings(DatabaseProvider.Postgres, $"{pg.TrimEnd(';')};Database={name}");
        return null;
    }
}
