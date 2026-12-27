using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Fdd.Cli.Commands;

/// <summary>The fdd server as any AI agent must reach it: started over stdio (local mode) or called over HTTP (team mode).</summary>
internal abstract record McpServerSpec;

internal sealed record StdioMcpServer(string Command, IReadOnlyList<string> Args) : McpServerSpec
{
    /// <summary>The same server, acting as another person (for an agent session).</summary>
    public StdioMcpServer? ActingAs(Guid personId)
    {
        var args = Args.ToList();
        var index = args.IndexOf("--person");
        if (index < 0 || index + 1 >= args.Count)
            return null;
        args[index + 1] = personId.ToString();
        return this with { Args = args };
    }
}

/// <param name="TokenVariable">The environment variable that holds the token. Config files only refer to it.</param>
/// <param name="Headers">Other headers, such as the toolkit version.</param>
internal sealed record HttpMcpServer(string Url, string? TokenVariable, IReadOnlyDictionary<string, string> Headers) : McpServerSpec;

/// <summary>How an AI agent writes its MCP server config. Each one refers to an environment variable in its own way.</summary>
internal enum McpFormat
{
    Claude,   // .mcp.json: mcpServers, ${VAR}
    Copilot,  // mcpServers with type local/http and tools, ${VAR}
    Cursor,   // .cursor/mcp.json: mcpServers, ${env:VAR}
    Gemini,   // .gemini/settings.json: mcpServers, httpUrl, ${VAR}
    OpenCode, // opencode.json: mcp, type local/remote, {env:VAR}
    Codex,    // .codex/config.toml: [mcp_servers.fdd], bearer_token_env_var
}

/// <summary>How the runner gives an agent session the fdd server, without the developer's identity.</summary>
internal enum SessionMcp
{
    /// <summary>A config file in the agents folder, named on the command line ({mcpConfig}).</summary>
    ConfigFileArgument,

    /// <summary>A config file in the agents folder, named by an environment variable.</summary>
    ConfigFileVariable,

    /// <summary>Command-line options ({mcpOptions}): no file.</summary>
    CommandLineOptions,

    /// <summary>The agent reads only its project file: it is written into the worktree, and git ignores it there.</summary>
    ProjectFile,
}

/// <summary>
/// An AI agent that FDD supports: where it reads skills, where and how it registers MCP servers, and how the runner
/// starts it headless. The skills (SKILL.md) and the fdd server are the same for all agents.
/// </summary>
/// <param name="Tried">True when a real headless run with this agent was done. False: built from the agent's documentation.</param>
internal sealed record AgentProfile(
    string Name,
    string DisplayName,
    string SkillsDirectory,
    McpFormat ProjectFormat,
    McpFormat SessionFormat,
    SessionMcp SessionMcp,
    string? ConfigVariable,
    string Command,
    string Prompt,
    bool Tried)
{
    public const string Default = "claude";

    /// <summary>The prompt for agents that read .agents/skills: they find a skill by its description, not by a command.</summary>
    private const string SkillPrompt =
        "Follow the agent-work skill (.agents/skills/agent-work/SKILL.md) for the FDD work item {workItemId}: do that one job, then stop.";

    /// <summary>The prompt for a job of `fdd agent hand-off`: the skill gives the agent some more freedom there.</summary>
    public string HandOffPrompt => Name == "claude" ? Prompt + " hand-off" : Prompt + " It is a job of a hand-off.";

    /// <summary>The prompt for a round of `fdd agent loop`: check the vision, then add the features that are missing.</summary>
    public string VisionPrompt => Name == "claude"
        ? "/vision-work"
        : "Follow the vision-work skill (.agents/skills/vision-work/SKILL.md): do one round of the project's vision, then stop.";

    private static readonly string SharedSkills = Path.Combine(".agents", "skills");

    public static readonly IReadOnlyDictionary<string, AgentProfile> All = new Dictionary<string, AgentProfile>(StringComparer.OrdinalIgnoreCase)
    {
        ["claude"] = new("claude", "Claude Code", Path.Combine(".claude", "skills"), McpFormat.Claude, McpFormat.Claude,
            SessionMcp.ConfigFileArgument, null,
            "claude -p \"{prompt}\" --mcp-config \"{mcpConfig}\" --strict-mcp-config --permission-mode acceptEdits --allowedTools \"mcp__fdd\" " + ShellRules("git"),
            "/agent-work {workItemId}", Tried: true),
        ["codex"] = new("codex", "OpenAI Codex CLI", SharedSkills, McpFormat.Codex, McpFormat.Codex,
            SessionMcp.CommandLineOptions, null,
            "codex exec --full-auto {mcpOptions} \"{prompt}\"", SkillPrompt, Tried: false),
        ["gemini"] = new("gemini", "Gemini CLI", SharedSkills, McpFormat.Gemini, McpFormat.Gemini,
            SessionMcp.ConfigFileVariable, "GEMINI_CLI_SYSTEM_SETTINGS_PATH",
            "gemini -p \"{prompt}\" --yolo", SkillPrompt, Tried: false),
        ["copilot"] = new("copilot", "GitHub Copilot CLI", SharedSkills, McpFormat.Claude, McpFormat.Copilot,
            SessionMcp.ConfigFileArgument, null,
            "copilot -p \"{prompt}\" --allow-all-tools --additional-mcp-config @{mcpConfig}", SkillPrompt, Tried: false),
        ["cursor"] = new("cursor", "Cursor CLI", SharedSkills, McpFormat.Cursor, McpFormat.Cursor,
            SessionMcp.ProjectFile, null,
            "cursor-agent -p \"{prompt}\" --force --approve-mcps", SkillPrompt, Tried: false),
        ["opencode"] = new("opencode", "OpenCode", SharedSkills, McpFormat.OpenCode, McpFormat.OpenCode,
            SessionMcp.ConfigFileVariable, "OPENCODE_CONFIG",
            "opencode run \"{prompt}\"", SkillPrompt, Tried: false),
    };

    /// <summary>
    /// The rules that let a Claude Code session run a program. On Windows it uses its PowerShell tool too, and a Bash
    /// rule does not apply there: without its own rule, a session cannot run the tests or commit.
    /// </summary>
    public static string ShellRules(string program) => $"\"Bash({program}:*)\" \"PowerShell({program} *)\"";

    public static string Names => string.Join(", ", All.Keys);

    /// <summary>A comma-separated list of agent names; null and the unknown names when one is not supported.</summary>
    public static (IReadOnlyList<AgentProfile>? Agents, string? Problem) Parse(string list)
    {
        var names = list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var unknown = names.Where(n => !All.ContainsKey(n)).ToList();
        if (names.Length == 0 || unknown.Count > 0)
            return (null, $"unknown agent \"{string.Join(", ", unknown)}\". Supported: {Names}.");
        return (names.Select(n => All[n]).Distinct().ToList(), null);
    }
}

/// <summary>Writes the fdd server into each agent's own MCP config format.</summary>
internal static partial class McpConfigs
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    /// <summary>Where an agent reads project MCP servers, relative to the project folder.</summary>
    public static string ProjectFile(McpFormat format) => format switch
    {
        McpFormat.Claude or McpFormat.Copilot => McpJsonFile.FileName,
        McpFormat.Cursor => Path.Combine(".cursor", "mcp.json"),
        McpFormat.Gemini => Path.Combine(".gemini", "settings.json"),
        McpFormat.OpenCode => "opencode.json",
        McpFormat.Codex => Path.Combine(".codex", "config.toml"),
        _ => throw new ArgumentOutOfRangeException(nameof(format)),
    };

    /// <summary>A config that holds only the fdd server: for an agent session.</summary>
    public static string Render(McpFormat format, McpServerSpec server)
    {
        if (format == McpFormat.Codex)
            return CodexTable(server);
        var root = new JsonObject { [RootKey(format)] = new JsonObject { [McpJsonFile.ServerKey] = Entry(format, server) } };
        return root.ToJsonString(Indented) + Environment.NewLine;
    }

    /// <summary>Adds or replaces the fdd server in the agent's project file, and keeps everything else in it.</summary>
    public static void WriteProjectFile(string directory, McpFormat format, McpServerSpec server)
    {
        var path = Path.Combine(directory, ProjectFile(format));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (format == McpFormat.Codex)
        {
            var text = File.Exists(path) ? File.ReadAllText(path) : "";
            File.WriteAllText(path, WithoutCodexTable(text).TrimEnd() + (text.Trim().Length > 0 ? "\n\n" : "") + CodexTable(server));
            return;
        }
        var root = File.Exists(path)
            ? JsonNode.Parse(File.ReadAllText(path)) as JsonObject ?? throw new InvalidDataException($"{path} is not a JSON object.")
            : new JsonObject();
        if (root[RootKey(format)] is not JsonObject servers)
        {
            servers = new JsonObject();
            root[RootKey(format)] = servers;
        }
        servers[McpJsonFile.ServerKey] = Entry(format, server);
        File.WriteAllText(path, root.ToJsonString(Indented) + Environment.NewLine);
    }

    /// <summary>Codex command-line options that add the fdd server for one run: -c key=value, values in TOML.</summary>
    public static IReadOnlyList<string> CodexOptions(McpServerSpec server)
    {
        var options = new List<string>();
        void Add(string key, string toml)
        {
            options.Add("-c");
            options.Add($"mcp_servers.{McpJsonFile.ServerKey}.{key}={toml}");
        }
        switch (server)
        {
            case StdioMcpServer stdio:
                Add("command", Toml(stdio.Command));
                Add("args", "[" + string.Join(", ", stdio.Args.Select(Toml)) + "]");
                break;
            case HttpMcpServer http:
                Add("url", Toml(http.Url));
                if (http.TokenVariable is not null)
                    Add("bearer_token_env_var", Toml(http.TokenVariable));
                if (http.Headers.Count > 0)
                    Add("http_headers", TomlTable(http.Headers));
                break;
        }
        return options;
    }

    private static string RootKey(McpFormat format) => format == McpFormat.OpenCode ? "mcp" : "mcpServers";

    private static JsonObject Entry(McpFormat format, McpServerSpec server) => server switch
    {
        StdioMcpServer stdio => format switch
        {
            McpFormat.Claude => new JsonObject { ["type"] = "stdio", ["command"] = stdio.Command, ["args"] = Array(stdio.Args) },
            McpFormat.Copilot => new JsonObject { ["type"] = "local", ["command"] = stdio.Command, ["args"] = Array(stdio.Args), ["tools"] = Array(["*"]) },
            McpFormat.OpenCode => new JsonObject { ["type"] = "local", ["command"] = Array([stdio.Command, .. stdio.Args]), ["enabled"] = true },
            _ => new JsonObject { ["command"] = stdio.Command, ["args"] = Array(stdio.Args) },
        },
        HttpMcpServer http => format switch
        {
            McpFormat.Gemini => new JsonObject { ["httpUrl"] = http.Url, ["headers"] = Headers(format, http) },
            McpFormat.OpenCode => new JsonObject { ["type"] = "remote", ["url"] = http.Url, ["headers"] = Headers(format, http), ["enabled"] = true },
            McpFormat.Copilot => new JsonObject { ["type"] = "http", ["url"] = http.Url, ["headers"] = Headers(format, http), ["tools"] = Array(["*"]) },
            McpFormat.Cursor => new JsonObject { ["url"] = http.Url, ["headers"] = Headers(format, http) },
            _ => new JsonObject { ["type"] = "http", ["url"] = http.Url, ["headers"] = Headers(format, http) },
        },
        _ => throw new ArgumentOutOfRangeException(nameof(server)),
    };

    /// <summary>The headers, with the token as a reference to its environment variable in the agent's own syntax.</summary>
    private static JsonObject Headers(McpFormat format, HttpMcpServer http)
    {
        var headers = new JsonObject();
        if (http.TokenVariable is { } name)
        {
            headers["Authorization"] = "Bearer " + format switch
            {
                McpFormat.Cursor => $"${{env:{name}}}",
                McpFormat.OpenCode => $"{{env:{name}}}",
                _ => $"${{{name}}}",
            };
        }
        foreach (var (key, value) in http.Headers)
            headers[key] = value;
        return headers;
    }

    private static JsonArray Array(IEnumerable<string> values) => new(values.Select(v => (JsonNode?)JsonValue.Create(v)).ToArray());

    private static string CodexTable(McpServerSpec server)
    {
        var text = new StringBuilder($"[mcp_servers.{McpJsonFile.ServerKey}]\n");
        switch (server)
        {
            case StdioMcpServer stdio:
                text.Append($"command = {Toml(stdio.Command)}\n");
                text.Append($"args = [{string.Join(", ", stdio.Args.Select(Toml))}]\n");
                break;
            case HttpMcpServer http:
                text.Append($"url = {Toml(http.Url)}\n");
                if (http.TokenVariable is not null)
                    text.Append($"bearer_token_env_var = {Toml(http.TokenVariable)}\n");
                if (http.Headers.Count > 0)
                    text.Append($"http_headers = {TomlTable(http.Headers)}\n");
                break;
        }
        return text.ToString();
    }

    /// <summary>The TOML text without the fdd table and its sub-tables.</summary>
    internal static string WithoutCodexTable(string toml)
    {
        var lines = toml.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var kept = new List<string>();
        var skipping = false;
        foreach (var line in lines)
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith('['))
                skipping = TableName().Match(trimmed) is { Success: true } m
                    && (m.Groups[1].Value == $"mcp_servers.{McpJsonFile.ServerKey}" || m.Groups[1].Value.StartsWith($"mcp_servers.{McpJsonFile.ServerKey}.", StringComparison.Ordinal));
            if (!skipping)
                kept.Add(line);
        }
        return string.Join('\n', kept);
    }

    private static string Toml(string value) =>
        "\"" + value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";

    private static string TomlTable(IReadOnlyDictionary<string, string> values) =>
        "{ " + string.Join(", ", values.Select(v => $"{Toml(v.Key)} = {Toml(v.Value)}")) + " }";

    [GeneratedRegex(@"^\[\[?\s*([^\]\s]+)\s*\]")]
    private static partial Regex TableName();
}
