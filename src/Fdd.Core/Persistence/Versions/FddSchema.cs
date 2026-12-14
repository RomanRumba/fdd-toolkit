using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Storage;

namespace Fdd.Core.Persistence.Versions;

/// <summary>What an upgrade did: the backup it made (SQLite) and the migrations it applied.</summary>
public sealed record UpgradeResult(string? Backup, IReadOnlyList<string> Applied);

/// <summary>The database was changed by a newer toolkit: this toolkit must not open it.</summary>
public sealed class FddSchemaTooNewException(string message) : InvalidOperationException(message);

/// <summary>A table or column that a downgrade deletes, with the number of rows that hold data in it.</summary>
public sealed record DataLoss(string Migration, string What, long Rows);

/// <summary>
/// Keeps the database and the running toolkit in step: refuses a database that a newer toolkit changed, upgrades
/// with a backup first, records each version that used the database, and brings a database back to an older version.
/// </summary>
public static class FddSchema
{
    /// <summary>
    /// The guard. Null when this toolkit knows every migration in the database; otherwise what is wrong and how to fix
    /// it. A toolkit that runs on a schema it does not know can damage data, so callers stop.
    /// </summary>
    public static async Task<string?> CheckAsync(FddDbContext db, CancellationToken ct)
    {
        var known = db.Database.GetMigrations().ToHashSet(StringComparer.Ordinal);
        var unknown = (await db.Database.GetAppliedMigrationsAsync(ct)).Where(m => !known.Contains(m)).ToList();
        if (unknown.Count == 0)
            return null;

        var newer = await NewestRecordedVersionAsync(db, ct);
        var by = newer is null ? "a newer version of the FDD Toolkit" : $"FDD Toolkit {newer}";
        return $"The database was changed by {by}, and this toolkit is {FddVersion.Current}. " +
               $"It does not know {unknown.Count} migration(s) in it ({string.Join(", ", unknown)}), so it does not open the database. " +
               $"Install the newer toolkit again, or bring the database back with the newer toolkit first: fdd downgrade --to {FddVersion.Current}.";
    }

    /// <summary>
    /// Checks the guard, copies a SQLite file before pending migrations change it, applies them, and records this
    /// version. Throws <see cref="FddSchemaTooNewException"/> when the guard fails.
    /// </summary>
    public static async Task<UpgradeResult> UpgradeAsync(FddDbContext db, DatabaseSettings settings, DateTime utcNow, CancellationToken ct)
    {
        FddDatabase.PrepareLocation(settings);
        if (await CheckAsync(db, ct) is { } problem)
            throw new FddSchemaTooNewException(problem);

        var pending = (await db.Database.GetPendingMigrationsAsync(ct)).ToList();
        string? backup = null;
        if (pending.Count > 0 && (await db.Database.GetAppliedMigrationsAsync(ct)).Any())
            backup = await FddBackup.BeforeMigrationAsync(settings, utcNow, ct);
        await db.Database.MigrateAsync(ct);
        await RecordAsync(db, utcNow, ct);
        return new UpgradeResult(backup, pending);
    }

    /// <summary>Adds a row for this version, unless the last row already says this version at this migration.</summary>
    public static async Task RecordAsync(FddDbContext db, DateTime utcNow, CancellationToken ct)
    {
        var last = db.Database.GetMigrations().LastOrDefault();
        if (last is null || !(await db.Database.GetAppliedMigrationsAsync(ct)).Contains(last))
            return; // not the full schema yet: nothing to record
        var latest = await db.Set<ToolkitVersionUse>().AsNoTracking()
            .OrderByDescending(v => v.UsedAt).ThenByDescending(v => v.Id).FirstOrDefaultAsync(ct);
        if (latest is not null && latest.Version == FddVersion.Current && latest.LastMigration == last)
            return;
        db.Set<ToolkitVersionUse>().Add(new ToolkitVersionUse { Version = FddVersion.Current, LastMigration = last, UsedAt = utcNow });
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// The last migration of <paramref name="version"/>: from the versions that used this database, else from the
    /// known releases. Null when neither knows the version.
    /// </summary>
    public static async Task<string?> LastMigrationOfAsync(FddDbContext db, string version, CancellationToken ct)
    {
        if (await HasVersionTableAsync(db, ct))
        {
            var used = await db.Set<ToolkitVersionUse>().AsNoTracking()
                .Where(v => v.Version == version)
                .OrderByDescending(v => v.UsedAt).ThenByDescending(v => v.Id)
                .Select(v => v.LastMigration).FirstOrDefaultAsync(ct);
            if (used is not null)
                return used;
        }
        return FddVersion.Releases.TryGetValue(version, out var release)
            ? db.Database.GetMigrations().FirstOrDefault(m => m.EndsWith("_" + release, StringComparison.Ordinal))
            : null;
    }

    /// <summary>The applied migrations after <paramref name="target"/>, newest first: what a downgrade undoes.</summary>
    public static async Task<IReadOnlyList<string>> MigrationsAfterAsync(FddDbContext db, string target, CancellationToken ct)
    {
        var applied = (await db.Database.GetAppliedMigrationsAsync(ct)).ToList();
        var index = applied.IndexOf(target);
        return index < 0 ? [] : applied.Skip(index + 1).Reverse().ToList();
    }

    /// <summary>
    /// The tables and columns that undoing <paramref name="migrations"/> deletes and that hold data now. Down steps
    /// that only delete empty things lose nothing, so they are not listed.
    /// </summary>
    public static async Task<IReadOnlyList<DataLoss>> DataLossAsync(FddDbContext db, IEnumerable<string> migrations, CancellationToken ct)
    {
        var assembly = db.GetService<IMigrationsAssembly>();
        var provider = db.Database.ProviderName!;
        var sql = db.GetService<ISqlGenerationHelper>();
        var losses = new List<DataLoss>();
        foreach (var id in migrations)
        {
            if (!assembly.Migrations.TryGetValue(id, out var type))
                continue;
            var migration = assembly.CreateMigration(type, provider);
            foreach (var operation in migration.DownOperations)
            {
                var (what, query) = operation switch
                {
                    DropTableOperation t => ($"table {t.Name}", $"SELECT CAST(COUNT(*) AS BIGINT) AS \"Value\" FROM {sql.DelimitIdentifier(t.Name, t.Schema)}"),
                    DropColumnOperation c => ($"column {c.Table}.{c.Name}",
                        $"SELECT CAST(COUNT(*) AS BIGINT) AS \"Value\" FROM {sql.DelimitIdentifier(c.Table, c.Schema)} WHERE {sql.DelimitIdentifier(c.Name)} IS NOT NULL"),
                    _ => (null, null),
                };
                if (what is null)
                    continue;
                long rows;
                try
                {
                    // ToList, not Single: EF would wrap the query in a subquery, which not every database accepts.
                    rows = (await db.Database.SqlQueryRaw<long>(query!).ToListAsync(ct)).Single();
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    continue; // the table or column is not there (an earlier step of this downgrade removes it): nothing to count
                }
                if (rows > 0)
                    losses.Add(new DataLoss(id, what, rows));
            }
        }
        return losses;
    }

    /// <summary>Undoes the migrations after <paramref name="target"/>, with the migrations' own Down steps.</summary>
    public static Task DowngradeAsync(FddDbContext db, string target, CancellationToken ct) =>
        db.GetService<IMigrator>().MigrateAsync(target, ct);

    private static async Task<string?> NewestRecordedVersionAsync(FddDbContext db, CancellationToken ct)
    {
        if (!await HasVersionTableAsync(db, ct))
            return null;
        try
        {
            // Raw SQL: the table may have columns that this toolkit's model does not know.
            var query = $"SELECT {Q(db, "Version")} AS \"Value\" FROM {Q(db, "FddVersions")} ORDER BY {Q(db, "UsedAt")} DESC, {Q(db, "Id")} DESC";
            // ToList, not First: in a subquery, SQL Server refuses ORDER BY.
            return (await db.Database.SqlQueryRaw<string>(query).ToListAsync(ct)).FirstOrDefault();
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return null;
        }
    }

    private static async Task<bool> HasVersionTableAsync(FddDbContext db, CancellationToken ct) =>
        (await db.Database.GetAppliedMigrationsAsync(ct)).Any(m => m.EndsWith("_" + VersionTableMigration, StringComparison.Ordinal));

    /// <summary>The migration that created the FddVersions table.</summary>
    internal const string VersionTableMigration = "ToolkitVersions";

    private static string Q(FddDbContext db, string name) => db.GetService<ISqlGenerationHelper>().DelimitIdentifier(name);
}
