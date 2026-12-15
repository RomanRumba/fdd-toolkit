using System.Text.Json.Nodes;
using Fdd.Cli.Commands;

namespace Fdd.Cli.Tests;

/// <summary>Every AI agent gets the skills in its own folder and the fdd server in its own config format.</summary>
public sealed class AgentProfileTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly CliTestBed _bed = new();

    public void Dispose() => _bed.Dispose();

    private string Read(string relative) => File.ReadAllText(Path.Combine(_bed.ProjectDirectory, relative));

    private JsonNode Json(string relative) => JsonNode.Parse(Read(relative))!;

    [Fact]
    public async Task Init_installs_the_skills_and_registers_the_server_for_each_agent()
    {
        Assert.Equal(0, await _bed.Run("init", "--agent", "claude,codex,gemini,copilot,cursor,opencode"));

        // Claude Code reads .claude/skills; the others share .agents/skills.
        Assert.True(File.Exists(Path.Combine(_bed.ProjectDirectory, ".claude", "skills", "agent-work", "SKILL.md")));
        Assert.True(File.Exists(Path.Combine(_bed.ProjectDirectory, ".agents", "skills", "agent-work", "SKILL.md")));

        var claude = Json(".mcp.json")["mcpServers"]!["fdd"]!;
        var command = claude["command"]!.GetValue<string>();
        var person = claude["args"]!.AsArray().Select(a => a!.GetValue<string>()).SkipWhile(a => a != "--person").ElementAt(1);

        var cursor = Json(Path.Combine(".cursor", "mcp.json"))["mcpServers"]!["fdd"]!;
        Assert.Equal(command, cursor["command"]!.GetValue<string>());
        Assert.Contains(person, cursor["args"]!.ToJsonString());

        var gemini = Json(Path.Combine(".gemini", "settings.json"))["mcpServers"]!["fdd"]!;
        Assert.Equal(command, gemini["command"]!.GetValue<string>());

        var opencode = Json("opencode.json")["mcp"]!["fdd"]!;
        Assert.Equal("local", opencode["type"]!.GetValue<string>());
        Assert.Equal(command, opencode["command"]![0]!.GetValue<string>());

        var codex = Read(Path.Combine(".codex", "config.toml"));
        Assert.Contains("[mcp_servers.fdd]", codex);
        Assert.Contains(person, codex);

        Assert.Contains("Agents     Claude Code, OpenAI Codex CLI, Gemini CLI, GitHub Copilot CLI, Cursor CLI, OpenCode", _bed.Out.ToString());
        var recorded = Json(TemplateInstaller.RecordFile)["agents"]!.AsArray().Select(a => a!.GetValue<string>());
        Assert.Equal(["claude", "codex", "gemini", "copilot", "cursor", "opencode"], recorded);
    }

    [Fact]
    public async Task An_agent_added_later_gets_its_files_and_is_kept_by_every_update()
    {
        Assert.Equal(0, await _bed.Run("init"));
        Assert.False(Directory.Exists(Path.Combine(_bed.ProjectDirectory, ".agents")));

        Assert.Equal(0, await _bed.Run("skills", "--agent", "codex"));

        Assert.True(File.Exists(Path.Combine(_bed.ProjectDirectory, ".agents", "skills", "build", "SKILL.md")));
        Assert.Contains("[mcp_servers.fdd]", Read(Path.Combine(".codex", "config.toml")));

        // A plain update keeps both agents.
        File.Delete(Path.Combine(_bed.ProjectDirectory, ".codex", "config.toml"));
        Assert.Equal(0, await _bed.Run("skills", "--update"));
        Assert.Contains("[mcp_servers.fdd]", Read(Path.Combine(".codex", "config.toml")));
        Assert.Equal(["claude", "codex"], Json(TemplateInstaller.RecordFile)["agents"]!.AsArray().Select(a => a!.GetValue<string>()));
    }

    [Fact]
    public void A_team_server_token_is_a_reference_in_each_agents_own_syntax()
    {
        var server = new HttpMcpServer("https://fdd.example.com/mcp", "FDD_TOKEN", new Dictionary<string, string> { ["X-Fdd-Version"] = "1.2.3" });

        string Auth(McpFormat format, string root = "mcpServers") =>
            JsonNode.Parse(McpConfigs.Render(format, server))![root]!["fdd"]!["headers"]!["Authorization"]!.GetValue<string>();

        Assert.Equal("Bearer ${FDD_TOKEN}", Auth(McpFormat.Claude));
        Assert.Equal("Bearer ${FDD_TOKEN}", Auth(McpFormat.Copilot));
        Assert.Equal("Bearer ${FDD_TOKEN}", Auth(McpFormat.Gemini));
        Assert.Equal("Bearer ${env:FDD_TOKEN}", Auth(McpFormat.Cursor));
        Assert.Equal("Bearer {env:FDD_TOKEN}", Auth(McpFormat.OpenCode, "mcp"));
        Assert.Equal("https://fdd.example.com/mcp", JsonNode.Parse(McpConfigs.Render(McpFormat.Gemini, server))!["mcpServers"]!["fdd"]!["httpUrl"]!.GetValue<string>());

        var codex = McpConfigs.Render(McpFormat.Codex, server);
        Assert.Contains("url = \"https://fdd.example.com/mcp\"", codex);
        Assert.Contains("bearer_token_env_var = \"FDD_TOKEN\"", codex);
        Assert.Contains("http_headers = { \"X-Fdd-Version\" = \"1.2.3\" }", codex);

        Assert.Equal(
            ["-c", "mcp_servers.fdd.url=\"https://fdd.example.com/mcp\"", "-c", "mcp_servers.fdd.bearer_token_env_var=\"FDD_TOKEN\"",
             "-c", "mcp_servers.fdd.http_headers={ \"X-Fdd-Version\" = \"1.2.3\" }"],
            McpConfigs.CodexOptions(server));
    }

    [Fact]
    public async Task The_codex_table_is_replaced_and_the_rest_of_the_file_is_kept()
    {
        var path = Path.Combine(_bed.ProjectDirectory, ".codex", "config.toml");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path,
            """
            model = "gpt-5"

            [mcp_servers.fdd]
            command = "old"

            [mcp_servers.fdd.env]
            A = "1"

            [mcp_servers.other]
            command = "other"
            """, Ct);

        McpConfigs.WriteProjectFile(_bed.ProjectDirectory, McpFormat.Codex, new StdioMcpServer(@"C:\tools\fdd-mcp.exe", ["--db", @"C:\data\fdd.db"]));

        var text = await File.ReadAllTextAsync(path, Ct);
        Assert.Contains("model = \"gpt-5\"", text);
        Assert.Contains("[mcp_servers.other]", text);
        Assert.DoesNotContain("old", text);
        Assert.DoesNotContain("[mcp_servers.fdd.env]", text);
        Assert.Contains("command = \"C:\\\\tools\\\\fdd-mcp.exe\"", text); // a TOML basic string escapes backslashes
        Assert.Contains("args = [\"--db\", \"C:\\\\data\\\\fdd.db\"]", text);
    }

    [Fact]
    public async Task Join_registers_the_team_server_for_each_agent_without_the_token()
    {
        // join checks the token with the server first; the files are tested on the spec join writes.
        Assert.Equal(0, await _bed.Run("init", "--agent", "claude"));
        var mcp = new McpJsonFile(_bed.ProjectDirectory);
        mcp.WriteFddHttpServer("https://fdd.example.com/mcp", "${FDD_TOKEN}");

        var written = SkillsCommand.WriteAgentConfigs(_bed.ProjectDirectory, [AgentProfile.All["cursor"], AgentProfile.All["opencode"]]);

        Assert.Equal([Path.Combine(".cursor", "mcp.json"), "opencode.json"], written);
        Assert.Equal("Bearer ${env:FDD_TOKEN}", Json(Path.Combine(".cursor", "mcp.json"))["mcpServers"]!["fdd"]!["headers"]!["Authorization"]!.GetValue<string>());
        Assert.Equal("remote", Json("opencode.json")["mcp"]!["fdd"]!["type"]!.GetValue<string>());
    }
}
