using Fdd.Core.Persistence;
using Fdd.Core.Persistence.Versions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Fdd.Core.Tests.Persistence;

/// <summary>
/// Upgrades, downgrades and the guard against a database that a newer toolkit changed. They run on a SQLite file, or
/// on the server that FDD_TEST_SQLSERVER or FDD_TEST_POSTGRES names, because each provider has its own Down steps.
/// </summary>
public sealed class VersionTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "fdd-version-tests", Guid.NewGuid().ToString("N"));
    private DatabaseSettings _settings = null!;
    private FddDbContext _db = null!;

    public ValueTask InitializeAsync()
    {
        Directory.CreateDirectory(_folder);
        _settings = TestDatabase.NewServerDatabase() ?? new DatabaseSettings(DatabaseProvider.Sqlite, Path.Combine(_folder, "fdd.db"));
        _db = new FddDbContext(new DbContextOptionsBuilder<FddDbContext>().UseFddDatabase(_settings, pooling: false).Options, TimeProvider.System);
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        if (!_settings.IsSqlite)
            await _db.Database.EnsureDeletedAsync(CancellationToken.None);
        await _db.DisposeAsync();
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);
    }

    private static readonly DateTime Monday = new(2026, 12, 14, 9, 0, 0, DateTimeKind.Utc);

    private string Migration(string name) => _db.Database.GetMigrations().Single(m => m.EndsWith("_" + name, StringComparison.Ordinal));

    [Fact]
    public async Task An_upgrade_records_the_version_once_with_its_last_migration()
    {
        var first = await FddSchema.UpgradeAsync(_db, _settings, Monday, Ct);
        await FddSchema.UpgradeAsync(_db, _settings, Monday.AddHours(1), Ct);

        Assert.Equal(_db.Database.GetMigrations(), first.Applied);
        var used = await _db.ToolkitVersions.AsNoTracking().ToListAsync(Ct);
        var row = Assert.Single(used);
        Assert.Equal(FddVersion.Current, row.Version);
        Assert.Equal(_db.Database.GetMigrations().Last(), row.LastMigration);
    }

    [Fact]
    public async Task A_database_that_a_newer_toolkit_changed_is_refused_with_that_version_and_the_fix()
    {
        await FddSchema.UpgradeAsync(_db, _settings, Monday, Ct);
        // What a later toolkit leaves behind: a migration this toolkit does not know, and its version.
        var history = _db.GetService<IHistoryRepository>();
        await _db.Database.ExecuteSqlRawAsync(history.GetInsertScript(new HistoryRow("29991231000000_FromTheFuture", "10.0.0")), Ct);
        _db.ToolkitVersions.Add(new ToolkitVersionUse { Version = "9.9.0", LastMigration = "29991231000000_FromTheFuture", UsedAt = Monday.AddDays(1) });
        await _db.SaveChangesAsync(Ct);

        var problem = await FddSchema.CheckAsync(_db, Ct);

        Assert.NotNull(problem);
        Assert.Contains("FDD Toolkit 9.9.0", problem);
        Assert.Contains("29991231000000_FromTheFuture", problem);
        Assert.Contains($"fdd downgrade --to {FddVersion.Current}", problem);
        await Assert.ThrowsAsync<FddSchemaTooNewException>(() => FddSchema.UpgradeAsync(_db, _settings, Monday, Ct));
    }

    [Fact]
    public async Task A_release_resolves_to_its_last_migration_on_this_database_type()
    {
        await FddSchema.UpgradeAsync(_db, _settings, Monday, Ct);

        Assert.Equal(Migration("AgentPeople"), await FddSchema.LastMigrationOfAsync(_db, "0.15.0", Ct));
        Assert.Equal(_db.Database.GetMigrations().Last(), await FddSchema.LastMigrationOfAsync(_db, FddVersion.Current, Ct));
        Assert.Null(await FddSchema.LastMigrationOfAsync(_db, "0.1.0", Ct));
    }

    [Fact]
    public async Task A_downgrade_names_the_data_it_deletes_and_an_upgrade_after_it_works_again()
    {
        await FddSchema.UpgradeAsync(_db, _settings, Monday, Ct);
        var target = Migration("AgentPeople");

        var undo = await FddSchema.MigrationsAfterAsync(_db, target, Ct);
        var losses = await FddSchema.DataLossAsync(_db, undo, Ct);

        Assert.Equal(Migration(FddSchema.VersionTableMigration), undo[^1]);
        var loss = Assert.Single(losses);
        Assert.Equal("table FddVersions", loss.What);
        Assert.Equal(1, loss.Rows);

        await FddSchema.DowngradeAsync(_db, target, Ct);
        Assert.Equal(target, (await _db.Database.GetAppliedMigrationsAsync(Ct)).Last());
        Assert.Null(await FddSchema.CheckAsync(_db, Ct));

        var again = await FddSchema.UpgradeAsync(_db, _settings, Monday.AddDays(1), Ct);
        Assert.Equal(undo.Reverse(), again.Applied);
    }

    [Fact]
    public async Task Every_migration_can_be_undone_one_at_a_time_and_applied_again()
    {
        var migrations = _db.Database.GetMigrations().ToList();
        var migrator = _db.GetService<IMigrator>();
        await migrator.MigrateAsync(cancellationToken: Ct);

        for (var i = migrations.Count - 2; i >= 0; i--)
        {
            await migrator.MigrateAsync(migrations[i], Ct);
            Assert.Equal(migrations[i], (await _db.Database.GetAppliedMigrationsAsync(Ct)).Last());
        }
        await migrator.MigrateAsync("0", Ct); // "0": before the first migration
        Assert.Empty(await _db.Database.GetAppliedMigrationsAsync(Ct));

        await migrator.MigrateAsync(cancellationToken: Ct);
        Assert.Equal(migrations, await _db.Database.GetAppliedMigrationsAsync(Ct));
    }
}
