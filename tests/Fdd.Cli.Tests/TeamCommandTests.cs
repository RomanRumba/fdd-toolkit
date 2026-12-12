using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Fdd.Cli.Commands;
using Fdd.Mcp.Hosting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace Fdd.Cli.Tests;

/// <summary>Team mode from the command line: server init and tokens on the server, join on a developer's machine.</summary>
public sealed partial class TeamCommandTests : IAsyncDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly CliTestBed _bed = new();
    private WebApplication? _server;

    private string Database => Path.Combine(_bed.DataRoot, "server", "fdd.db");

    public async ValueTask DisposeAsync()
    {
        if (_server is not null)
        {
            await _server.StopAsync(CancellationToken.None);
            await _server.DisposeAsync();
        }
        SqliteConnection.ClearAllPools();
        _bed.Dispose();
    }

    [GeneratedRegex("fdd_[A-Za-z0-9_-]{20,}")]
    private static partial Regex TokenPattern();

    private async Task<string> ServerInit()
    {
        var exit = await _bed.Run("server", "init", "--db", Database, "--project-name", "Shop");
        Assert.True(exit == 0, _bed.Error.ToString());
        return TokenPattern().Match(_bed.Out.ToString()).Value;
    }

    /// <summary>The real team server on the database server init made, reached through an in-memory handler.</summary>
    private async Task StartServer()
    {
        _server = HttpHost.Build(["--db", Database], configureHost: b =>
        {
            b.WebHost.UseTestServer();
            b.Logging.ClearProviders();
        });
        await HttpHost.MigrateAsync(_server);
        await _server.StartAsync(Ct);
        var server = _server.GetTestServer();
        _bed.HttpHandler = server.CreateHandler;
    }

    [Fact]
    public async Task Server_init_creates_the_project_and_its_admin_and_shows_the_admin_token_once()
    {
        var token = await ServerInit();

        Assert.NotEmpty(token);
        Assert.Contains("Sam Solo <sam@example.test>, roles: project-owner, sysadmin, senior-developer", _bed.Out.ToString());
        Assert.Contains("fdd-mcp serve --db", _bed.Out.ToString());

        Assert.Equal(0, await _bed.Run("token", "list", "--db", Database));
        Assert.Contains("Sam Solo <sam@example.test>  \"admin\"  active, last used never", _bed.Out.ToString());
        Assert.DoesNotContain(token, _bed.Out.ToString());
    }

    [Fact]
    public async Task A_token_is_created_for_a_person_in_the_project_and_revoked_by_id()
    {
        await ServerInit();

        Assert.Equal(0, await _bed.Run("token", "create", "--db", Database, "--email", "sam@example.test", "--name", "laptop", "--expires-days", "90"));
        Assert.Matches(TokenPattern(), _bed.Out.ToString());
        Assert.Contains("valid until", _bed.Out.ToString());

        await _bed.Run("token", "list", "--db", Database);
        var laptop = _bed.Out.ToString().Split('\n').Single(l => l.Contains("\"laptop\""));
        var id = laptop.Split(' ')[0];

        Assert.Equal(0, await _bed.Run("token", "revoke", "--db", Database, "--id", id));
        await _bed.Run("token", "list", "--db", Database);
        Assert.Contains("\"laptop\"  revoked", _bed.Out.ToString());
    }

    [Fact]
    public async Task Only_people_on_the_server_get_a_token()
    {
        await ServerInit();

        Assert.Equal(1, await _bed.Run("token", "create", "--db", Database, "--email", "stranger@example.test"));
        Assert.Contains("is not in this project", _bed.Error.ToString());
    }

    [Fact]
    public async Task Joining_checks_the_token_and_registers_the_server_without_the_token_in_mcp_json()
    {
        var token = await ServerInit();
        await StartServer();
        _bed.Variables[JoinCommand.TokenVariable] = token;

        var exit = await _bed.Run("join", "--url", "http://localhost/");

        Assert.True(exit == 0, _bed.Error.ToString());
        Assert.Contains("Joined Shop on http://localhost.", _bed.Out.ToString());
        Assert.Contains("roles: project-owner, senior-developer, sysadmin", _bed.Out.ToString());
        var text = await File.ReadAllTextAsync(_bed.McpJsonPath, Ct);
        Assert.DoesNotContain(token, text);
        var fdd = JsonNode.Parse(text)!["mcpServers"]!["fdd"]!;
        Assert.Equal("http", fdd["type"]!.GetValue<string>());
        Assert.Equal("http://localhost/mcp", fdd["url"]!.GetValue<string>());
        Assert.Equal("Bearer ${FDD_TOKEN}", fdd["headers"]!["Authorization"]!.GetValue<string>());
        Assert.True(File.Exists(Path.Combine(_bed.ProjectDirectory, ".claude", "skills", "new-feature", "SKILL.md")));
    }

    [Fact]
    public async Task Without_FDD_TOKEN_join_asks_for_the_token_and_says_how_to_keep_it()
    {
        _bed.Secret = await ServerInit();
        await StartServer();

        Assert.Equal(0, await _bed.Run("join", "--url", "http://localhost/mcp"));

        Assert.Equal(["Personal access token: "], _bed.Prompts);
        Assert.Contains("FDD_TOKEN", _bed.Out.ToString());
        Assert.DoesNotContain(_bed.Secret, _bed.Out.ToString());
    }

    [Fact]
    public async Task A_rejected_token_leaves_the_folder_untouched()
    {
        await ServerInit();
        await StartServer();
        _bed.Variables[JoinCommand.TokenVariable] = "fdd_wrong";

        Assert.Equal(1, await _bed.Run("join", "--url", "http://localhost"));

        Assert.Contains("did not accept the token", _bed.Error.ToString());
        Assert.False(File.Exists(_bed.McpJsonPath));
    }

    [Fact]
    public async Task Connections_are_added_on_the_server_and_a_joined_folder_points_there()
    {
        var token = await ServerInit();
        _bed.Secret = "pat-123";

        var exit = await _bed.Run("connection", "add", "--db", Database, "--email", "sam@example.test",
            "--name", "ado", "--type", "azure-devops", "--url", "https://dev.azure.com/contoso");
        Assert.True(exit == 0, _bed.Error.ToString());

        await StartServer();
        _bed.Variables[JoinCommand.TokenVariable] = token;
        await _bed.Run("join", "--url", "http://localhost");
        Assert.Equal(1, await _bed.Run("connection", "list"));
        Assert.Contains("uses the team server at http://localhost/mcp", _bed.Error.ToString());
    }

    [Theory]
    [InlineData("https://fdd.example.com", "https://fdd.example.com")]
    [InlineData("https://fdd.example.com/", "https://fdd.example.com")]
    [InlineData("https://fdd.example.com/mcp", "https://fdd.example.com")]
    [InlineData("http://host:5080/team/", "http://host:5080/team")]
    [InlineData("ftp://fdd.example.com", null)]
    [InlineData("fdd.example.com", null)]
    public void Server_urls_are_normalized(string url, string? expected) =>
        Assert.Equal(expected, JoinCommand.ServerUrl(url));
}
