using System.Text.Json.Nodes;
using Fdd.Cli.Commands;
using Fdd.Core.Domain.People;
using Fdd.Core.Persistence;
using Fdd.Core.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Fdd.Cli.Tests;

public sealed class InitCommandTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly CliTestBed _bed = new();

    public void Dispose() => _bed.Dispose();

    [Fact]
    public async Task Init_with_defaults_sets_up_a_solo_project()
    {
        var exit = await _bed.Run("init");

        Assert.True(exit == 0, _bed.Error.ToString());
        var server = ReadFddServer();
        Assert.Equal("stdio", server["type"]!.GetValue<string>());
        Assert.Equal(Path.Combine(_bed.ToolDirectory, OperatingSystem.IsWindows() ? "fdd-mcp.exe" : "fdd-mcp"), server["command"]!.GetValue<string>());

        var args = server["args"]!.AsArray().Select(a => a!.GetValue<string>()).ToList();
        var database = args[args.IndexOf("--db") + 1];
        var projectId = Guid.Parse(args[args.IndexOf("--project") + 1]);
        var personId = Guid.Parse(args[args.IndexOf("--person") + 1]);
        Assert.StartsWith(_bed.DataRoot, database);
        Assert.True(File.Exists(database));
        Assert.True(Directory.Exists(Path.Combine(_bed.ProjectDirectory, "docs", "features", "todo")));

        await using var services = CliServices.For(new DatabaseSettings(DatabaseProvider.Sqlite, database));
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FddDbContext>();

        var project = await db.Projects.SingleAsync(Ct);
        Assert.Equal((projectId, "shop"), (project.Id, project.Name));
        var person = await db.People.SingleAsync(Ct);
        Assert.Equal((personId, "Sam Solo", "sam@example.test"), (person.Id, person.Name, person.Email));
        Assert.Equal(BuiltInRoles.All.Count, await db.PersonRoles.CountAsync(pr => pr.PersonId == personId, Ct));
        var settings = await Settings(db, projectId);
        Assert.Equal(0, settings.MinimumApprovals);
        Assert.False(settings.DesignReviewBeforeBuild);
        Assert.True(settings.CodeReviewBeforeCompletion); // by the builder's fresh agent
        Assert.Equal(Presets.All[Presets.Solo].Count, await db.SettingsHistory.CountAsync(Ct));
    }

    [Fact]
    public async Task A_connection_string_with_a_password_is_never_written_to_mcp_json()
    {
        var exit = await _bed.Run("init", "--db-provider", "postgres", "--db", "Host=pg01;Database=fdd;Username=fdd;Password=s3cret!");

        Assert.Equal(1, exit);
        Assert.Contains("holds a password", _bed.Error.ToString());
        Assert.False(File.Exists(_bed.McpJsonPath));
        Assert.DoesNotContain("s3cret", _bed.Out.ToString() + _bed.Error.ToString());
    }

    [Fact]
    public async Task A_connection_string_without_a_provider_is_refused_not_guessed()
    {
        var exit = await _bed.Run("init", "--db", "Server=sql01;Database=fdd;Trusted_Connection=True");

        Assert.Equal(1, exit);
        Assert.Contains("--db-provider sqlserver or --db-provider postgres", _bed.Error.ToString());
        Assert.False(File.Exists(_bed.McpJsonPath));
    }

    [Fact]
    public async Task An_installed_server_is_registered_by_name_so_mcp_json_is_portable()
    {
        _bed.InstalledServer = Path.Combine(_bed.ToolDirectory, "installed", "fdd-mcp.exe");

        Assert.Equal(0, await _bed.Run("init"));

        Assert.Equal("fdd-mcp", ReadFddServer()["command"]!.GetValue<string>());
        Assert.Contains("fdd-mcp, registered", _bed.Out.ToString());
    }

    [Fact]
    public async Task An_explicit_server_path_wins_over_the_installed_one()
    {
        _bed.InstalledServer = Path.Combine(_bed.ToolDirectory, "installed", "fdd-mcp.exe");
        var mine = Path.Combine(_bed.ToolDirectory, OperatingSystem.IsWindows() ? "fdd-mcp.exe" : "fdd-mcp");

        Assert.Equal(0, await _bed.Run("init", "--server", mine));

        Assert.Equal(mine, ReadFddServer()["command"]!.GetValue<string>());
    }

    [Fact]
    public async Task Options_override_the_defaults()
    {
        var database = Path.Combine(_bed.DataRoot, "custom", "my.db");

        var exit = await _bed.Run("init", "--project-name", "Shop Floor", "--name", "Pat Owner", "--email=pat@example.test",
            "--preset", "company", "--roles", "project-owner, stakeholder", "--db", database);

        Assert.True(exit == 0, _bed.Error.ToString());
        Assert.True(File.Exists(database));
        await using var services = CliServices.For(new DatabaseSettings(DatabaseProvider.Sqlite, database));
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FddDbContext>();
        Assert.Equal("Shop Floor", (await db.Projects.SingleAsync(Ct)).Name);
        Assert.Equal(2, await db.PersonRoles.CountAsync(Ct));
        Assert.Equal(2, (await Settings(db, (await db.Projects.SingleAsync(Ct)).Id)).MinimumApprovals);
    }

    [Fact]
    public async Task Other_servers_in_mcp_json_are_kept()
    {
        await File.WriteAllTextAsync(_bed.McpJsonPath,
            """{ "mcpServers": { "other": { "command": "other.exe" } }, "extra": true }""", Ct);

        Assert.Equal(0, await _bed.Run("init"));

        var root = JsonNode.Parse(await File.ReadAllTextAsync(_bed.McpJsonPath, Ct))!;
        Assert.Equal("other.exe", root["mcpServers"]!["other"]!["command"]!.GetValue<string>());
        Assert.True(root["extra"]!.GetValue<bool>());
        Assert.NotNull(root["mcpServers"]!["fdd"]);
    }

    [Fact]
    public async Task Running_init_twice_needs_force_and_then_a_new_database()
    {
        Assert.Equal(0, await _bed.Run("init"));

        Assert.Equal(1, await _bed.Run("init"));
        Assert.Contains("--force", _bed.Error.ToString());

        Assert.Equal(1, await _bed.Run("init", "--force"));
        Assert.Contains("already exists", _bed.Error.ToString());
        Assert.Contains("--db", _bed.Error.ToString());

        Assert.Equal(0, await _bed.Run("init", "--force", "--db", Path.Combine(_bed.DataRoot, "second.db")));
    }

    [Fact]
    public async Task Without_git_identity_or_options_init_explains_what_is_missing()
    {
        _bed.Git.Clear();

        var exit = await _bed.Run("init");

        Assert.Equal(1, exit);
        Assert.Contains("--name", _bed.Error.ToString());
        Assert.Contains("--email", _bed.Error.ToString());
        Assert.False(File.Exists(_bed.McpJsonPath));
    }

    [Theory]
    [InlineData("--preset", "enterprise", "Unknown preset")]
    [InlineData("--roles", "wizard", "Unknown role")]
    [InlineData("--email", "not-an-email", "valid email")]
    public async Task Bad_values_are_refused_before_anything_is_registered(string option, string value, string message)
    {
        var exit = await _bed.Run("init", option, value);

        Assert.Equal(1, exit);
        Assert.Contains(message, _bed.Error.ToString());
        Assert.False(File.Exists(_bed.McpJsonPath));
    }

    [Fact]
    public async Task A_missing_server_executable_is_reported()
    {
        var exit = await _bed.Run("init", "--server", Path.Combine(_bed.ToolDirectory, "nope.exe"));

        Assert.Equal(1, exit);
        Assert.Contains("fdd-mcp server was not found", _bed.Error.ToString());
    }

    [Fact]
    public void The_default_database_is_per_project_folder_and_outside_it()
    {
        // A rooted path on this operating system: C:\ on Windows, / on Linux and macOS.
        var root = Path.GetPathRoot(Path.GetTempPath())!;
        var data = Path.Combine(root, "data");
        var a = InitCommand.DefaultDatabasePath(data, Path.Combine(root, "Repos", "shop"));
        var b = InitCommand.DefaultDatabasePath(data, Path.Combine(root, "Other", "shop"));

        Assert.Equal(a, InitCommand.DefaultDatabasePath(data, Path.Combine(root, "REPOS", "SHOP")));
        Assert.NotEqual(a, b);
        Assert.StartsWith(Path.Combine(data, "shop-"), a);
    }

    private static async Task<ProjectSettings> Settings(FddDbContext db, Guid projectId) =>
        ProjectSettings.From(await db.Settings.Where(s => s.ProjectId == projectId).ToDictionaryAsync(s => s.Key, s => s.Value, Ct));

    private JsonObject ReadFddServer() =>
        JsonNode.Parse(File.ReadAllText(_bed.McpJsonPath))!["mcpServers"]!["fdd"]!.AsObject();
}
