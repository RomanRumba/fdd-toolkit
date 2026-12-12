using Fdd.Core.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Tests;

internal sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;
}

/// <summary>
/// An in-memory SQLite database with the real migrations applied. The connection stays open
/// for the life of the object, so several contexts can share one database.
/// </summary>
internal sealed class SqliteTestDatabase : IDisposable
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    public SqliteTestDatabase()
    {
        _connection.Open();
        using var db = CreateContext();
        db.Database.Migrate();
    }

    public FixedClock Clock { get; } = new(new DateTimeOffset(2026, 11, 19, 12, 0, 0, TimeSpan.Zero));

    public FddDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<FddDbContext>().UseSqlite(_connection).StrictQueries().Options, Clock);

    public void Dispose() => _connection.Dispose();
}

internal static class StrictQueryOptions
{
    /// <summary>
    /// Turns two query warnings into failures, so tests catch them: several collections loaded in one join (rows
    /// multiply), and Skip/Take without an order (the result can change between runs). Production only logs them.
    /// </summary>
    public static DbContextOptionsBuilder StrictQueries(this DbContextOptionsBuilder options) =>
        options.ConfigureWarnings(w => w.Throw(
            Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.MultipleCollectionIncludeWarning,
            Microsoft.EntityFrameworkCore.Diagnostics.CoreEventId.RowLimitingOperationWithoutOrderByWarning));

    public static DbContextOptionsBuilder<T> StrictQueries<T>(this DbContextOptionsBuilder<T> options) where T : DbContext
    {
        ((DbContextOptionsBuilder)options).StrictQueries();
        return options;
    }
}
