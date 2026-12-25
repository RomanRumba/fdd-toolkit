using System.Text.Json.Nodes;
using Fdd.Cli.Commands;
using Fdd.Core.Persistence.Versions;
using Microsoft.Data.Sqlite;

namespace Fdd.Cli.Tests;

/// <summary>fdd update, fdd downgrade and fdd restore, and the guard in fdd migrate.</summary>
public sealed class UpgradeCommandTests : IDisposable
{
    private readonly CliTestBed _bed = new();

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        _bed.Dispose();
    }

    private string DatabasePath => InitCommand.DefaultDatabasePath(_bed.DataRoot, _bed.ProjectDirectory);
    private string RuntimeRoot => Path.Combine(_bed.DataRoot, "runtime");

    private JsonObject FddEntry() =>
        (JsonNode.Parse(File.ReadAllText(_bed.McpJsonPath))!["mcpServers"]!["fdd"] as JsonObject)!;

    private List<string> Args() => FddEntry()["args"]!.AsArray().Select(a => a!.GetValue<string>()).ToList();

    private List<string> Scalars(string sql)
    {
        using var connection = new SqliteConnection($"Data Source={DatabasePath};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        var values = new List<string>();
        while (reader.Read())
            values.Add(reader.GetString(0));
        return values;
    }

    private void Execute(string sql)
    {
        using var connection = new SqliteConnection($"Data Source={DatabasePath};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    /// <summary>A project set up with the installed fdd-mcp tool of this version, so .mcp.json starts a copy.</summary>
    private async Task InitWithInstalledServer()
    {
        _bed.InstalledServer = Path.Combine(_bed.ToolDirectory, "installed", "fdd-mcp.exe");
        _bed.FakeServerOfVersion(FddVersion.Current);
        Assert.Equal(0, await _bed.Run("init"));
    }

    [Fact]
    public async Task Init_starts_a_copy_of_the_installed_server_of_its_version()
    {
        await InitWithInstalledServer();

        Assert.Equal("dotnet", FddEntry()["command"]!.GetValue<string>());
        Assert.Equal(Path.Combine(RuntimeRoot, FddVersion.Current, "fdd-mcp.dll"), Args()[0]);
        Assert.Contains("--db", Args());
        Assert.Contains("--person", Args());
    }

    [Fact]
    public async Task Update_moves_a_project_from_the_installed_tool_to_a_copy_and_deletes_unused_copies()
    {
        _bed.InstalledServer = Path.Combine(_bed.ToolDirectory, "installed", "fdd-mcp.exe");
        Assert.Equal(0, await _bed.Run("init")); // no copy: the server cannot make one
        Assert.Equal("fdd-mcp", FddEntry()["command"]!.GetValue<string>());
        var argsBefore = Args();
        var unused = Path.Combine(RuntimeRoot, "0.0.1");
        Directory.CreateDirectory(unused);
        File.WriteAllText(Path.Combine(unused, "fdd-mcp.dll"), "old");

        _bed.FakeServerOfVersion(FddVersion.Current);
        Assert.Equal(0, await _bed.Run("update"));

        Assert.Equal("dotnet", FddEntry()["command"]!.GetValue<string>());
        Assert.Equal([Path.Combine(RuntimeRoot, FddVersion.Current, "fdd-mcp.dll"), .. argsBefore], Args());
        Assert.False(Directory.Exists(unused));
        Assert.Contains("Deleted the unused server copy 0.0.1", _bed.Out.ToString());
        Assert.Contains("up to date", _bed.Out.ToString());
        Assert.Contains(FddVersion.Current, Scalars("SELECT Version FROM FddVersions"));
    }

    [Fact]
    public async Task A_ready_to_run_server_starts_as_its_own_file_and_can_go_back_to_a_dll_and_the_tool()
    {
        _bed.InstalledServer = Path.Combine(_bed.ToolDirectory, "installed", "fdd-mcp.exe");
        _bed.FakeServerOfVersion(FddVersion.Current, "fdd-mcp.exe");
        Assert.Equal(0, await _bed.Run("init"));
        var exe = Path.Combine(RuntimeRoot, FddVersion.Current, "fdd-mcp.exe");
        Assert.Equal(exe, FddEntry()["command"]!.GetValue<string>());
        Assert.StartsWith("--", Args()[0]);
        var arguments = Args();

        Assert.Equal(exe, new McpJsonFile(_bed.ProjectDirectory).ReadRuntimeEntry());

        Assert.Equal(0, await _bed.Run("downgrade", "--to", "0.15.0", "--yes"));
        Assert.Equal("fdd-mcp", FddEntry()["command"]!.GetValue<string>());
        Assert.Equal(arguments, Args());
    }

    [Fact]
    public async Task Update_changes_nothing_when_fdd_mcp_is_another_version()
    {
        await InitWithInstalledServer();
        var before = File.ReadAllText(_bed.McpJsonPath);

        _bed.FakeServerOfVersion("0.1.0");
        Assert.Equal(1, await _bed.Run("update"));

        Assert.Contains($"fdd is {FddVersion.Current} but fdd-mcp is 0.1.0", _bed.Error.ToString());
        Assert.Contains("Nothing was changed", _bed.Error.ToString());
        Assert.Equal(before, File.ReadAllText(_bed.McpJsonPath));
    }

    [Fact]
    public async Task Update_in_team_mode_tells_the_server_the_projects_version()
    {
        var mcp = new McpJsonFile(_bed.ProjectDirectory);
        mcp.WriteFddHttpServer("https://fdd.example.test/mcp", "${FDD_TOKEN}");
        mcp.SetFddHeader(McpJsonFile.VersionHeader, "0.15.0");

        Assert.Equal(0, await _bed.Run("update", "--no-skills"));

        var headers = FddEntry()["headers"]!;
        Assert.Equal(FddVersion.Current, headers[McpJsonFile.VersionHeader]!.GetValue<string>());
        Assert.Equal("Bearer ${FDD_TOKEN}", headers["Authorization"]!.GetValue<string>());
    }

    [Fact]
    public async Task Downgrade_shows_what_it_deletes_and_changes_nothing_without_yes()
    {
        await InitWithInstalledServer();

        Assert.Equal(1, await _bed.Run("downgrade", "--to", "0.15.0"));

        var output = _bed.Out.ToString();
        Assert.Contains("_ToolkitVersions", output);
        Assert.Contains("table FddVersions: 1 row(s) with data", output);
        Assert.Contains("Nothing was changed", output);
        Assert.EndsWith("_PanelExperts", Scalars("SELECT MigrationId FROM __EFMigrationsHistory ORDER BY MigrationId").Last());
    }

    [Fact]
    public async Task Downgrade_with_yes_copies_the_database_undoes_the_migrations_and_starts_the_installed_tool()
    {
        await InitWithInstalledServer();

        Assert.Equal(0, await _bed.Run("downgrade", "--to", "0.15.0", "--yes"));

        Assert.EndsWith("_AgentPeople", Scalars("SELECT MigrationId FROM __EFMigrationsHistory ORDER BY MigrationId").Last());
        Assert.Single(Directory.GetFiles(Path.Combine(Path.GetDirectoryName(DatabasePath)!, "backups")));
        Assert.Equal("fdd-mcp", FddEntry()["command"]!.GetValue<string>());
        Assert.StartsWith("--", Args()[0]);
        var output = _bed.Out.ToString();
        Assert.Contains("install 0.15.0. It has no files to download, so build it from the source", output);
        Assert.DoesNotContain("dotnet tool", output);
        Assert.Contains("fdd skills --update", output);
    }

    [Fact]
    public async Task Downgrade_shows_the_install_script_for_a_version_with_a_download()
    {
        await InitWithInstalledServer();

        Assert.Equal(0, await _bed.Run("downgrade", "--to", "0.17.0", "--yes"));

        var output = _bed.Out.ToString();
        Assert.Contains(InstallAdvice.Command("0.17.0"), output);
        Assert.DoesNotContain("dotnet tool", output);
        Assert.Contains("fdd update", output);
    }

    [Fact]
    public void Install_commands_use_the_script_of_the_system()
    {
        Assert.EndsWith("install.ps1 | iex", InstallAdvice.Command(windows: true));
        Assert.EndsWith("install.ps1))) -Version 0.17.0", InstallAdvice.Command("0.17.0", windows: true));
        Assert.EndsWith("install.sh | sh", InstallAdvice.Command(windows: false));
        Assert.EndsWith("install.sh | sh -s -- 0.17.0", InstallAdvice.Command("0.17.0", windows: false));
    }

    [Fact]
    public async Task Downgrade_refuses_a_version_it_does_not_know()
    {
        await InitWithInstalledServer();

        Assert.Equal(1, await _bed.Run("downgrade", "--to", "0.1.0", "--yes"));

        Assert.Contains("no record of version 0.1.0", _bed.Error.ToString());
    }

    [Fact]
    public async Task Migrate_refuses_a_database_that_a_newer_toolkit_changed()
    {
        await InitWithInstalledServer();
        Execute("INSERT INTO __EFMigrationsHistory (MigrationId, ProductVersion) VALUES ('29991231000000_FromTheFuture', '10.0.0')");
        Execute($"INSERT INTO FddVersions (Id, Version, LastMigration, UsedAt) VALUES ('{Guid.NewGuid()}', '9.9.0', '29991231000000_FromTheFuture', '2999-01-01 00:00:00')");

        Assert.Equal(1, await _bed.Run("migrate"));
        Assert.Contains("FDD Toolkit 9.9.0", _bed.Error.ToString());

        Assert.Equal(1, await _bed.Run("update"));
        Assert.Contains("29991231000000_FromTheFuture", _bed.Error.ToString());
    }

    [Fact]
    public async Task Restore_puts_a_copy_back_after_a_copy_of_the_current_database()
    {
        await InitWithInstalledServer();
        Assert.Equal(0, await _bed.Run("backup", "--out", "saved.db"));
        Execute("DELETE FROM FddVersions");

        Assert.Equal(1, await _bed.Run("restore", "--from", "saved.db"));
        Assert.Contains("Nothing was changed", _bed.Out.ToString());
        Assert.Empty(Scalars("SELECT Version FROM FddVersions"));

        Assert.Equal(0, await _bed.Run("restore", "--from", "saved.db", "--yes"));
        Assert.Contains(FddVersion.Current, Scalars("SELECT Version FROM FddVersions"));
        Assert.Single(Directory.GetFiles(Path.Combine(Path.GetDirectoryName(DatabasePath)!, "backups")));
    }
}
