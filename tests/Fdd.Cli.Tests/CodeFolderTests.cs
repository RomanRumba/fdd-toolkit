using System.Text.Json.Nodes;
using Fdd.Cli.Commands;

namespace Fdd.Cli.Tests;

/// <summary>FDD in a folder of its own (`fdd init --code`), and its move into the codebase (`fdd adopt`).</summary>
public sealed class CodeFolderTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly CliTestBed _bed = new();

    private string Code => _bed.ProjectDirectory;
    private string Fdd => _bed.ProjectDirectory + "-fdd";

    public async ValueTask InitializeAsync()
    {
        await Git.Run(Code, "init", "-b", "main");
        await File.WriteAllTextAsync(Path.Combine(Code, "README.md"), "The shop.", Ct);
    }

    public ValueTask DisposeAsync()
    {
        _bed.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task Init_writes_nothing_into_the_codebase_and_tells_the_agents_where_it_is()
    {
        Assert.Equal(0, await _bed.Run("init", "--code", ".", "--dir", Fdd, "--agent", "claude,codex,gemini"));

        Assert.Equal("?? README.md", (await Git.Run(Code, "status", "--porcelain", "--ignored")).Output);
        Assert.True(File.Exists(Path.Combine(Fdd, ".claude", "skills", "sync-code", "SKILL.md")));
        Assert.True(Directory.Exists(Path.Combine(Fdd, ".git")));
        foreach (var name in new[] { "CLAUDE.md", "AGENTS.md", "GEMINI.md" })
            Assert.Contains($"git -C \"{Code}\"", await File.ReadAllTextAsync(Path.Combine(Fdd, name), Ct));
        Assert.Equal([Code], await AdditionalFolders());
        Assert.Contains("set up for shop.", _bed.Out.ToString()); // the codebase names the project
    }

    [Fact]
    public async Task An_update_writes_the_block_again_and_keeps_the_users_own_text_and_settings()
    {
        Assert.Equal(0, await _bed.Run("init", "--code", Code, "--dir", Fdd));
        var claude = Path.Combine(Fdd, "CLAUDE.md");
        var written = await File.ReadAllTextAsync(claude, Ct);
        await File.WriteAllTextAsync(claude, "My rule above.\n" + written.Replace("## FDD works from a separate folder", "Old text") + "My rule below.\n", Ct);
        var settings = Path.Combine(Fdd, CodeFolder.ClaudeSettings);
        await File.WriteAllTextAsync(settings, """{ "permissions": { "allow": ["Bash(ls:*)"], "additionalDirectories": ["/other"] }, "x": 1 }""", Ct);

        Assert.Equal(0, await _bed.Run("skills", "--update", "--dir", Fdd));
        Assert.Equal(0, await _bed.Run("skills", "--update", "--dir", Fdd)); // the record keeps the code folder

        Assert.Equal("My rule above.\n" + written + "My rule below.\n", await File.ReadAllTextAsync(claude, Ct));
        Assert.Equal(["/other", Code], await AdditionalFolders());
        Assert.Contains("Bash(ls:*)", await File.ReadAllTextAsync(settings, Ct));
    }

    [Fact]
    public async Task The_two_folders_must_be_separate()
    {
        Assert.Equal(1, await _bed.Run("init", "--code", Code));
        Assert.Contains("folder of its own", _bed.Error.ToString());
        Assert.Equal(1, await _bed.Run("init", "--code", Code, "--dir", Path.Combine(Code, "fdd")));
        Assert.Equal(1, await _bed.Run("init", "--code", Path.Combine(Code, "missing"), "--dir", Fdd));
        Assert.Contains("does not exist", _bed.Error.ToString());
        Assert.False(Directory.Exists(Fdd));
        Assert.Equal(1, await _bed.Run("init", "--code", Code, "--dir", Path.GetDirectoryName(Code)!));
    }

    [Fact]
    public async Task The_agent_runner_says_that_it_needs_fdd_in_the_codebase()
    {
        Assert.Equal(0, await _bed.Run("init", "--code", Code, "--dir", Fdd));
        Assert.Equal(0, await _bed.Run("agent", "add", "--name", "Agent One", "--dir", Fdd));
        _bed.AgentSession = (_, _) => throw new InvalidOperationException("No session should start.");

        Assert.Equal(1, await _bed.Run("agent", "run", "--dir", Fdd));

        Assert.Contains("fdd adopt", _bed.Error.ToString());
    }

    [Fact]
    public async Task Adopt_copies_fdd_into_the_codebase_with_the_same_records_and_overwrites_nothing()
    {
        Assert.Equal(1, await _bed.Run("adopt"));
        Assert.Equal(0, await _bed.Run("init", "--code", Code, "--dir", Fdd));
        await File.WriteAllTextAsync(Path.Combine(Fdd, "docs", "coding-rules.md"), "Rules from the trial.", Ct);
        await File.WriteAllTextAsync(Path.Combine(Fdd, "docs", "restrictions.md"), "No cloud.", Ct);
        Directory.CreateDirectory(Path.Combine(Code, "docs"));
        await File.WriteAllTextAsync(Path.Combine(Code, "docs", "coding-rules.md"), "The team's rules.", Ct);
        await File.WriteAllTextAsync(_bed.McpJsonPath, """{ "mcpServers": { "other": { "command": "x" } } }""", Ct);

        Assert.Equal(0, await _bed.Run("adopt", "--dir", Fdd));

        Assert.Equal("The team's rules.", await File.ReadAllTextAsync(Path.Combine(Code, "docs", "coding-rules.md"), Ct));
        Assert.Contains(Path.Combine("docs", "coding-rules.md"), _bed.Out.ToString());
        Assert.Equal("No cloud.", await File.ReadAllTextAsync(Path.Combine(Code, "docs", "restrictions.md"), Ct));
        var servers = JsonNode.Parse(await File.ReadAllTextAsync(_bed.McpJsonPath, Ct))!["mcpServers"]!;
        Assert.NotNull(servers["other"]);
        Assert.Equal(new McpJsonFile(Fdd).ReadFddArgument("--db"), new McpJsonFile(Code).ReadFddArgument("--db"));
        Assert.Null(await TemplateInstaller.ReadCodeFolder(Code, Ct));
        Assert.False(File.Exists(Path.Combine(Code, "CLAUDE.md")));

        // The codebase is a normal FDD project now: its unchanged skills are up to date.
        Assert.Equal(0, await _bed.Run("skills", "--update"));
        Assert.DoesNotContain(".new", _bed.Out.ToString());
        Assert.Equal(1, await _bed.Run("adopt", "--dir", Fdd));
    }

    private async Task<List<string>> AdditionalFolders() =>
        JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(Fdd, CodeFolder.ClaudeSettings), Ct))!["permissions"]!["additionalDirectories"]!
            .AsArray().Select(f => f!.GetValue<string>()).ToList();
}
