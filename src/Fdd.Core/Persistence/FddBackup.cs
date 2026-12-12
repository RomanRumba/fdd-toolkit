using Microsoft.Data.Sqlite;

namespace Fdd.Core.Persistence;

/// <summary>
/// Copies a SQLite database with SQLite's online backup, so the copy is consistent even while the fdd server has the
/// file open. Backups go to a "backups" folder next to the database (outside the repo by default). A database server
/// (SQL Server, PostgreSQL) is backed up with its own tools; see <see cref="ServerAdvice"/>.
/// </summary>
public static class FddBackup
{
    /// <summary>How many automatic backups made before migrations are kept; older ones are deleted.</summary>
    public const int KeptBeforeMigration = 5;

    private const string BeforeMigrationSuffix = "-before-migration";

    public static string BackupFolder(DatabaseSettings db) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(db.Database)) ?? ".", "backups");

    /// <summary>e.g. backups/fdd-20261201-143005.db, or with "-before-migration" for automatic ones.</summary>
    public static string DefaultPath(DatabaseSettings db, DateTime utcNow, bool beforeMigration = false) =>
        Path.Combine(BackupFolder(db),
            $"{Path.GetFileNameWithoutExtension(db.Database)}-{utcNow:yyyyMMdd-HHmmss}{(beforeMigration ? BeforeMigrationSuffix : "")}.db");

    /// <summary>Copies the SQLite database to <paramref name="target"/>. The target must not exist.</summary>
    public static async Task BackupSqliteAsync(DatabaseSettings db, string target, CancellationToken ct)
    {
        if (!db.IsSqlite)
            throw new InvalidOperationException("Only a SQLite database is backed up by the toolkit.");
        if (!File.Exists(db.Database))
            throw new FileNotFoundException($"{db.Database} does not exist.", db.Database);
        target = Path.GetFullPath(target);
        if (File.Exists(target))
            throw new IOException($"{target} already exists.");
        if (string.Equals(target, Path.GetFullPath(db.Database), StringComparison.OrdinalIgnoreCase))
            throw new IOException("The backup cannot replace the database itself.");

        var folder = Path.GetDirectoryName(target);
        if (!string.IsNullOrEmpty(folder))
            Directory.CreateDirectory(folder);

        await using var source = new SqliteConnection($"Data Source={db.Database};Mode=ReadOnly;Pooling=False");
        await using var copy = new SqliteConnection($"Data Source={target};Pooling=False");
        await source.OpenAsync(ct);
        await copy.OpenAsync(ct);
        source.BackupDatabase(copy);
    }

    /// <summary>
    /// Before pending migrations change a SQLite file, copies it, and deletes the oldest automatic copies beyond
    /// <see cref="KeptBeforeMigration"/>. Returns the backup path, or null when nothing was copied (not SQLite, or a
    /// new database with nothing in it yet).
    /// </summary>
    public static async Task<string?> BeforeMigrationAsync(DatabaseSettings db, DateTime utcNow, CancellationToken ct)
    {
        if (!db.IsSqlite || !File.Exists(db.Database) || new FileInfo(db.Database).Length == 0)
            return null;

        var target = DefaultPath(db, utcNow, beforeMigration: true);
        if (File.Exists(target))
            return target; // a second start in the same second: the copy is already there
        await BackupSqliteAsync(db, target, ct);

        var name = Path.GetFileNameWithoutExtension(db.Database);
        var old = Directory.GetFiles(BackupFolder(db), $"{name}-*{BeforeMigrationSuffix}.db")
            .OrderByDescending(Path.GetFileName, StringComparer.Ordinal)
            .Skip(KeptBeforeMigration);
        foreach (var file in old)
        {
            try { File.Delete(file); }
            catch (IOException) { /* in use: try again next time */ }
        }
        return target;
    }

    /// <summary>What to tell someone who asks the toolkit to back up a database server.</summary>
    public static string ServerAdvice(DatabaseSettings db) => db.Provider switch
    {
        DatabaseProvider.SqlServer =>
            "The toolkit backs up only SQLite files. Back up the SQL Server database with the server's own tools, e.g. " +
            "BACKUP DATABASE [<database>] TO DISK = N'<file>.bak' WITH COPY_ONLY, or your scheduled server backups.",
        DatabaseProvider.Postgres =>
            "The toolkit backs up only SQLite files. Back up the PostgreSQL database with the server's own tools, e.g. " +
            "pg_dump --format=custom --file=<file>.dump <database>, or your scheduled server backups.",
        _ => "",
    };
}
