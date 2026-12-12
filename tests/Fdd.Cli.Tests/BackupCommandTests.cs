using Fdd.Cli.Commands;
using Fdd.Core.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace Fdd.Cli.Tests;

public sealed class BackupCommandTests : IDisposable
{
    private readonly CliTestBed _bed = new();

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        _bed.Dispose();
    }

    private CancellationToken Ct => TestContext.Current.CancellationToken;

    private string DatabasePath => InitCommand.DefaultDatabasePath(_bed.DataRoot, _bed.ProjectDirectory);

    private static long CountProjects(string file)
    {
        using var connection = new SqliteConnection($"Data Source={file};Mode=ReadOnly;Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM Projects";
        return (long)command.ExecuteScalar()!;
    }

    [Fact]
    public async Task Backup_copies_the_database_from_mcp_json_to_the_backups_folder()
    {
        Assert.Equal(0, await _bed.Run("init"));

        Assert.Equal(0, await _bed.Run("backup"));

        var backups = Directory.GetFiles(Path.Combine(Path.GetDirectoryName(DatabasePath)!, "backups"), "fdd-*.db");
        var backup = Assert.Single(backups);
        Assert.Contains(backup, _bed.Out.ToString());
        Assert.Equal(1, CountProjects(backup));
    }

    [Fact]
    public async Task Backup_writes_to_out_and_never_overwrites()
    {
        Assert.Equal(0, await _bed.Run("init"));
        var target = Path.Combine(_bed.ProjectDirectory, "copy.db");

        Assert.Equal(0, await _bed.Run("backup", "--out", "copy.db"));
        Assert.Equal(1, CountProjects(target));

        Assert.Equal(1, await _bed.Run("backup", "--out", "copy.db"));
        Assert.Contains("already exists", _bed.Error.ToString());
    }

    [Fact]
    public async Task Backup_of_a_database_server_points_to_the_server_tools()
    {
        Assert.Equal(1, await _bed.Run("backup", "--db-provider", "postgres", "--db", "Host=localhost;Database=fdd"));
        Assert.Contains("pg_dump", _bed.Error.ToString());
    }

    [Fact]
    public async Task Backup_before_init_says_to_run_init()
    {
        Assert.Equal(1, await _bed.Run("backup"));
        Assert.Contains("fdd init", _bed.Error.ToString());
    }

    [Fact]
    public async Task Migrate_copies_an_existing_database_before_upgrading_it()
    {
        var database = Path.Combine(_bed.DataRoot, "old.db");
        Directory.CreateDirectory(_bed.DataRoot);
        var settings = new DatabaseSettings(DatabaseProvider.Sqlite, database);
        await using (var services = CliServices.For(settings))
        await using (var scope = services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FddDbContext>();
            await db.GetService<IMigrator>().MigrateAsync("20261119222639_Initial", Ct);
        }

        Assert.Equal(0, await _bed.Run("migrate", "--db", database));

        Assert.Contains("Copied the database to", _bed.Out.ToString());
        var backup = Assert.Single(Directory.GetFiles(Path.Combine(_bed.DataRoot, "backups"), "old-*-before-migration.db"));
        Assert.Equal(0, CountProjects(backup)); // a readable copy of the old schema
    }

    [Fact]
    public async Task The_server_copies_an_existing_database_before_upgrading_it()
    {
        var database = Path.Combine(_bed.DataRoot, "server.db");
        Directory.CreateDirectory(_bed.DataRoot);
        var settings = new DatabaseSettings(DatabaseProvider.Sqlite, database);
        await using var services = CliServices.For(settings);
        await using (var scope = services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<FddDbContext>().GetService<IMigrator>().MigrateAsync("20261119222639_Initial", Ct);

        await Fdd.Mcp.Hosting.McpServerSetup.MigrateAsync(services, settings, Ct);
        await Fdd.Mcp.Hosting.McpServerSetup.MigrateAsync(services, settings, Ct); // up to date: no second copy

        Assert.Single(Directory.GetFiles(Path.Combine(_bed.DataRoot, "backups"), "server-*-before-migration.db"));
    }

    [Fact]
    public async Task Migrate_of_a_new_database_makes_no_copy()
    {
        var database = Path.Combine(_bed.DataRoot, "empty.db");
        Directory.CreateDirectory(_bed.DataRoot);
        await File.WriteAllBytesAsync(database, [], Ct);

        Assert.Equal(0, await _bed.Run("migrate", "--db", database));

        Assert.False(Directory.Exists(Path.Combine(_bed.DataRoot, "backups")));
    }

    [Fact]
    public async Task Only_the_last_five_copies_before_migrations_are_kept()
    {
        Assert.Equal(0, await _bed.Run("init"));
        var settings = new DatabaseSettings(DatabaseProvider.Sqlite, DatabasePath);
        var start = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);

        for (var i = 0; i < 7; i++)
            await FddBackup.BeforeMigrationAsync(settings, start.AddMinutes(i), Ct);
        await FddBackup.BackupSqliteAsync(settings, FddBackup.DefaultPath(settings, start), Ct); // a manual one

        var folder = FddBackup.BackupFolder(settings);
        var automatic = Directory.GetFiles(folder, "*-before-migration.db").Select(Path.GetFileName).Order().ToList();
        Assert.Equal(FddBackup.KeptBeforeMigration, automatic.Count);
        Assert.Equal("fdd-20261201-080200-before-migration.db", automatic[0]);
        Assert.Single(Directory.GetFiles(folder, "fdd-20261201-080000.db")); // manual copies are never deleted
    }
}
