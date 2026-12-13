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
        ["headers"] = new JsonObject { ["Authorization"] = $"Bearer {token}" },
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

    /// <summary>The fdd entry's url (team mode), or null.</summary>
    public string? ReadFddUrl() => ReadServers()?[ServerKey]?["url"]?.GetValue<string>();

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
