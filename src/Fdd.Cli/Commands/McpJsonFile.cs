using System.Text.Json;
using System.Text.Json.Nodes;

namespace Fdd.Cli.Commands;

/// <summary>
/// The project's .mcp.json, where Claude Code looks for project MCP servers. Only the "fdd" entry is
/// written; every other server and setting in the file is kept as it was.
/// </summary>
internal sealed class McpJsonFile(string projectDirectory)
{
    public const string ServerKey = "fdd";
    public const string FileName = ".mcp.json";

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public string Path { get; } = System.IO.Path.Combine(projectDirectory, FileName);

    public bool HasFddServer() => ReadServers()?[ServerKey] is not null;

    /// <summary>The value of an argument of the fdd entry, such as "--db".</summary>
    public string? ReadFddArgument(string name)
    {
        var args = ReadServers()?[ServerKey]?["args"]?.AsArray().Select(a => a?.GetValue<string>()).ToList();
        if (args is null)
            return null;
        var index = args.IndexOf(name);
        return index >= 0 && index + 1 < args.Count ? args[index + 1] : null;
    }

    /// <summary>Local mode: the agent starts the server.</summary>
    public void WriteFddServer(string command, IReadOnlyList<string> args) => WriteEntry(new JsonObject
    {
        ["type"] = "stdio",
        ["command"] = command,
        ["args"] = new JsonArray(args.Select(a => (JsonNode?)JsonValue.Create(a)).ToArray()),
    });

    /// <summary>Team mode: the agent calls a server over HTTP. <paramref name="token"/> is a ${VARIABLE} reference, not a secret.</summary>
    public void WriteFddHttpServer(string url, string token) => WriteEntry(new JsonObject
    {
        ["type"] = "http",
        ["url"] = url,
        ["headers"] = new JsonObject
        {
            ["Authorization"] = $"Bearer {token}",
            [VersionHeader] = Fdd.Core.Persistence.Versions.FddVersion.Current,
        },
    });

    /// <summary>
    /// The fdd entry as an MCP config of its own, acting as another person: for an agent session that must not use
    /// the developer's identity.
    /// </summary>
    public string? FddConfigActingAs(Guid personId)
    {
        if (ReadServers()?[ServerKey]?.DeepClone() is not JsonObject entry || entry["args"] is not JsonArray args)
            return null;
        var values = args.Select(a => a?.GetValue<string>()).ToList();
        var index = values.IndexOf("--person");
        if (index < 0 || index + 1 >= values.Count)
            return null;
        args[index + 1] = personId.ToString();
        return new JsonObject { ["mcpServers"] = new JsonObject { [ServerKey] = entry } }.ToJsonString(Indented);
    }

    /// <summary>
    /// The server copy that the fdd entry starts, or null when it starts another command, such as the installed
    /// fdd-mcp tool or a server that --server named. A copy is either a dll (dotnet &lt;runtime&gt;\fdd-mcp.dll) or a
    /// ready-to-run file (&lt;runtime&gt;\fdd-mcp.exe) in a folder that fdd-mcp install-runtime marked as complete.
    /// </summary>
    public string? ReadRuntimeEntry()
    {
        var entry = ReadServers()?[ServerKey];
        var command = entry?["command"]?.GetValue<string>();
        if (command == DotnetCommand)
        {
            var first = entry!["args"]?.AsArray().FirstOrDefault()?.GetValue<string>();
            return first is not null && first.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? first : null;
        }
        return command is not null && System.IO.Path.IsPathRooted(command)
            && File.Exists(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(command)!, CompleteMarker))
            ? command
            : null;
    }

    /// <summary>The file that fdd-mcp install-runtime writes into a complete server copy.</summary>
    public const string CompleteMarker = ".complete";

    /// <summary>The command of the fdd entry (local mode), or null.</summary>
    public string? ReadFddCommand() => ReadServers()?[ServerKey]?["command"]?.GetValue<string>();

    /// <summary>
    /// Changes only how the server starts and keeps its arguments: with <paramref name="runtimeEntry"/>, as
    /// dotnet &lt;runtimeEntry&gt; for a dll or as the file itself; without it, as <paramref name="command"/> (for
    /// example the installed fdd-mcp tool).
    /// </summary>
    public void SetFddLaunch(string command, string? runtimeEntry)
    {
        var startsDll = ReadFddCommand() == DotnetCommand && ReadRuntimeEntry() is not null;
        var root = ReadRoot();
        if (root["mcpServers"]?[ServerKey] is not JsonObject entry)
            throw new InvalidOperationException($"{Path} registers no fdd server.");
        var values = (entry["args"] as JsonArray ?? []).Select(a => a?.GetValue<string>()).ToList();
        if (startsDll && values.Count > 0)
            values.RemoveAt(0);
        var dll = runtimeEntry is not null && runtimeEntry.EndsWith(".dll", StringComparison.OrdinalIgnoreCase);
        if (dll)
            values.Insert(0, runtimeEntry);
        entry["command"] = dll ? DotnetCommand : runtimeEntry ?? command;
        entry["args"] = new JsonArray(values.Select(a => (JsonNode?)JsonValue.Create(a)).ToArray());
        File.WriteAllText(Path, root.ToJsonString(Indented) + Environment.NewLine);
    }

    /// <summary>Team mode: sets one header of the fdd entry and keeps the others.</summary>
    public void SetFddHeader(string name, string value)
    {
        var root = ReadRoot();
        if (root["mcpServers"]?[ServerKey] is not JsonObject entry)
            throw new InvalidOperationException($"{Path} registers no fdd server.");
        if (entry["headers"] is not JsonObject headers)
        {
            headers = new JsonObject();
            entry["headers"] = headers;
        }
        headers[name] = value;
        File.WriteAllText(Path, root.ToJsonString(Indented) + Environment.NewLine);
    }

    public const string DotnetCommand = "dotnet";

    /// <summary>The header that tells a team server which toolkit version the project's skills are for.</summary>
    public const string VersionHeader = "X-Fdd-Version";

    private JsonObject ReadRoot() => File.Exists(Path)
        ? JsonNode.Parse(File.ReadAllText(Path)) as JsonObject ?? throw new InvalidDataException($"{Path} is not a JSON object.")
        : new JsonObject();

    /// <summary>The fdd entry as a server description that any agent's config can be written from; null when there is none.</summary>
    public McpServerSpec? ReadFddSpec()
    {
        var entry = ReadServers()?[ServerKey];
        if (entry?["url"]?.GetValue<string>() is { } url)
        {
            string? tokenVariable = null;
            var headers = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var (name, value) in entry["headers"] as JsonObject ?? [])
            {
                var text = value?.GetValue<string>() ?? "";
                if (string.Equals(name, "Authorization", StringComparison.OrdinalIgnoreCase)
                    && System.Text.RegularExpressions.Regex.Match(text, @"^Bearer \$\{(\w+)\}$") is { Success: true } reference)
                    tokenVariable = reference.Groups[1].Value;
                else
                    headers[name] = text;
            }
            return new HttpMcpServer(url, tokenVariable, headers);
        }
        if (entry?["command"]?.GetValue<string>() is { } command)
            return new StdioMcpServer(command, (entry["args"] as JsonArray ?? []).Select(a => a?.GetValue<string>() ?? "").ToList());
        return null;
    }

    /// <summary>The fdd entry's url (team mode), or null.</summary>
    public string? ReadFddUrl() => ReadServers()?[ServerKey]?["url"]?.GetValue<string>();

    /// <summary>Registers the same fdd server in another folder's file.</summary>
    public void CopyFddServerTo(McpJsonFile target) =>
        target.WriteEntry(ReadServers()?[ServerKey]?.DeepClone() as JsonObject ?? throw new InvalidOperationException($"{Path} registers no fdd server."));

    private void WriteEntry(JsonObject entry)
    {
        var root = File.Exists(Path)
            ? JsonNode.Parse(File.ReadAllText(Path)) as JsonObject ?? throw new InvalidDataException($"{Path} is not a JSON object.")
            : new JsonObject();

        if (root["mcpServers"] is not JsonObject servers)
        {
            servers = new JsonObject();
            root["mcpServers"] = servers;
        }

        servers[ServerKey] = entry;
        File.WriteAllText(Path, root.ToJsonString(Indented) + Environment.NewLine);
    }

    private JsonObject? ReadServers()
    {
        if (!File.Exists(Path))
            return null;
        return (JsonNode.Parse(File.ReadAllText(Path)) as JsonObject)?["mcpServers"] as JsonObject;
    }
}
