using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Fdd.Core.Persistence;

public enum DatabaseProvider
{
    Sqlite,
    SqlServer,
    Postgres,
}

/// <summary>
/// Where the toolkit's database is: the provider the user chose (`--db-provider` or FDD_DB_PROVIDER; SQLite when not
/// given) and the database (`--db` or FDD_DB): a file path for SQLite, a connection string for SQL Server and
/// PostgreSQL. The toolkit never guesses the provider from the text.
/// </summary>
public sealed record DatabaseSettings(DatabaseProvider Provider, string Database)
{
    public bool IsSqlite => Provider == DatabaseProvider.Sqlite;

    /// <summary>The names `--db-provider` accepts, as written in .mcp.json and on command lines.</summary>
    public string ProviderName => FddDatabase.NameOf(Provider);

    public override string ToString() => FddDatabase.Describe(this);
}

/// <summary>
/// Opens the toolkit's database with the provider the user chose. The model is the same for every provider; the
/// migrations are not, because EF Core writes provider-specific column types into them. SQLite's migrations live in
/// Fdd.Core, the others in their own assemblies (<see cref="MigrationsAssembly"/>).
/// </summary>
public static class FddDatabase
{
    public const string SqlServerMigrationsAssembly = "Fdd.Persistence.SqlServer";
    public const string PostgresMigrationsAssembly = "Fdd.Persistence.Postgres";

    /// <summary>The provider names, for help texts.</summary>
    public const string ProviderNames = "sqlite, sqlserver or postgres";

    public static string NameOf(DatabaseProvider provider) => provider switch
    {
        DatabaseProvider.SqlServer => "sqlserver",
        DatabaseProvider.Postgres => "postgres",
        _ => "sqlite",
    };

    public static string? MigrationsAssembly(DatabaseProvider provider) => provider switch
    {
        DatabaseProvider.SqlServer => SqlServerMigrationsAssembly,
        DatabaseProvider.Postgres => PostgresMigrationsAssembly,
        _ => null, // Fdd.Core itself
    };

    /// <summary>
    /// Reads the user's choice. Returns null and a message when it is not usable: an unknown provider, no database, or
    /// a connection string given without saying which server it is for.
    /// </summary>
    public static (DatabaseSettings? Settings, string? Problem) Parse(string? provider, string? database)
    {
        if (string.IsNullOrWhiteSpace(database))
            return (null, "No database. Pass --db <SQLite file or connection string>, or set FDD_DB.");

        DatabaseProvider? chosen = (provider ?? "").Trim().ToLowerInvariant() switch
        {
            "" or "sqlite" => DatabaseProvider.Sqlite,
            "sqlserver" or "mssql" => DatabaseProvider.SqlServer,
            "postgres" or "postgresql" or "npgsql" => DatabaseProvider.Postgres,
            _ => null,
        };
        if (chosen is not { } kind)
            return (null, $"Unknown database provider \"{provider}\". Use {ProviderNames}.");

        database = database.Trim();
        if (kind == DatabaseProvider.Sqlite && database.Contains('='))
            return (null, "--db looks like a connection string, but the provider is SQLite. Say which server it is for: " +
                "--db-provider sqlserver or --db-provider postgres (or FDD_DB_PROVIDER).");
        if (kind != DatabaseProvider.Sqlite && !database.Contains('='))
            return (null, $"With --db-provider {NameOf(kind)}, --db is a connection string, e.g. \"Host=...;Database=fdd\".");

        return (new DatabaseSettings(kind, kind == DatabaseProvider.Sqlite ? Path.GetFullPath(database) : database), null);
    }

    /// <param name="pooling">False for short-lived tools (the CLI), so the SQLite file is released at once.</param>
    public static DbContextOptionsBuilder UseFddDatabase(this DbContextOptionsBuilder options, DatabaseSettings db, bool pooling = true) =>
        db.Provider switch
        {
            DatabaseProvider.SqlServer => options.UseSqlServer(db.Database, sql => sql.MigrationsAssembly(SqlServerMigrationsAssembly)),
            DatabaseProvider.Postgres => options.UseNpgsql(db.Database, pg => pg.MigrationsAssembly(PostgresMigrationsAssembly)),
            _ => options.UseSqlite($"Data Source={db.Database}" + (pooling ? "" : ";Pooling=False")),
        };

    public static DbContextOptionsBuilder<T> UseFddDatabase<T>(this DbContextOptionsBuilder<T> options, DatabaseSettings db, bool pooling = true)
        where T : DbContext
    {
        ((DbContextOptionsBuilder)options).UseFddDatabase(db, pooling);
        return options;
    }

    /// <summary>For messages: the file path, or the server and database without credentials.</summary>
    public static string Describe(DatabaseSettings db)
    {
        try
        {
            return db.Provider switch
            {
                DatabaseProvider.SqlServer when new SqlConnectionStringBuilder(db.Database) is var sql
                    => $"SQL Server {sql.DataSource}, database {sql.InitialCatalog}",
                DatabaseProvider.Postgres when new NpgsqlConnectionStringBuilder(db.Database) is var pg
                    => $"PostgreSQL {pg.Host}{(pg.Port is 5432 or 0 ? "" : ":" + pg.Port)}, database {pg.Database}",
                _ => db.Database,
            };
        }
        catch (ArgumentException)
        {
            return $"{NameOf(db.Provider)} (connection string not readable)";
        }
    }

    /// <summary>True when a connection string carries a password, so it must stay out of files and output.</summary>
    public static bool HasPassword(DatabaseSettings db)
    {
        try
        {
            return db.Provider switch
            {
                DatabaseProvider.SqlServer => !string.IsNullOrEmpty(new SqlConnectionStringBuilder(db.Database).Password),
                DatabaseProvider.Postgres => !string.IsNullOrEmpty(new NpgsqlConnectionStringBuilder(db.Database).Password),
                _ => false,
            };
        }
        catch (ArgumentException)
        {
            return true; // not readable: treat it as secret
        }
    }

    /// <summary>
    /// Whether a SQLite file exists. For a database server it says yes: the first query then shows the real problem
    /// (server not reachable, no database, no access) instead of a guess.
    /// </summary>
    public static bool Exists(DatabaseSettings db) => !db.IsSqlite || File.Exists(db.Database);

    /// <summary>For a SQLite file, creates its folder; a server database is created by the migrations.</summary>
    public static void PrepareLocation(DatabaseSettings db)
    {
        if (!db.IsSqlite)
            return;
        var folder = Path.GetDirectoryName(Path.GetFullPath(db.Database));
        if (!string.IsNullOrEmpty(folder))
            Directory.CreateDirectory(folder);
    }
}
