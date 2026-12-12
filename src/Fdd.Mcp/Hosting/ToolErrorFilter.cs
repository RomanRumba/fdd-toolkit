using System.Text.Json;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Fdd.Mcp.Hosting;

/// <summary>
/// When a tool's arguments cannot be read (a wrong type, such as "true" in quotes for a true/false value, or text
/// where a list of objects is expected), the MCP library answers only "An error occurred invoking 'x'.", which an
/// agent takes as a rule it must not retry, and which does not say what was wrong. This replaces that message with
/// one that names the first argument that does not match the tool's input schema and says to correct it and call
/// again. The server's own refusals already explain themselves, so they pass unchanged.
/// </summary>
internal static class ToolErrorFilter
{
    internal const string LibraryMessage = "An error occurred invoking";

    public static McpRequestHandler<CallToolRequestParams, CallToolResult> Apply(
        McpRequestHandler<CallToolRequestParams, CallToolResult> next) =>
        async (request, ct) =>
        {
            CallToolResult result;
            try
            {
                result = await next(request, ct);
            }
            catch (Exception e) when (e is JsonException or ArgumentException or FormatException or InvalidCastException)
            {
                // Thrown while the library reads the arguments, before the tool runs; the library would answer only
                // with its generic message.
                return ArgumentsNotRead(request);
            }

            return result.IsError == true && result.Content.OfType<TextContentBlock>().Any(b => b.Text.StartsWith(LibraryMessage, StringComparison.Ordinal))
                ? ArgumentsNotRead(request)
                : result;
        };

    private static CallToolResult ArgumentsNotRead(RequestContext<CallToolRequestParams> request)
    {
        var tool = request.MatchedPrimitive as McpServerTool;
        if (tool is null && request.Params?.Name is { } name)
            request.Server.ServerOptions.ToolCollection?.TryGetPrimitive(name, out tool);
        var schema = tool?.ProtocolTool.InputSchema;
        var problems = schema is { } s ? Mismatches(s, request.Params?.Arguments).Take(MaxProblems).ToList() : [];
        return ArgumentsNotRead(request.Params?.Name, problems.Count == 0 ? null : string.Join("; ", problems));
    }

    private const int MaxProblems = 3;

    /// <summary>The arguments that do not match the schema, e.g. "requirements[0]: expected object, got string".</summary>
    internal static IEnumerable<string> Mismatches(JsonElement schema, IDictionary<string, JsonElement>? arguments)
    {
        var args = arguments ?? new Dictionary<string, JsonElement>();
        var properties = schema.TryGetProperty("properties", out var p) ? p : default;
        foreach (var (name, value) in args)
        {
            if (properties.ValueKind != JsonValueKind.Object)
                break;
            if (!properties.TryGetProperty(name, out var property))
                yield return $"{name}: the tool has no such argument";
            else if (Check(property, value, name) is { } problem)
                yield return problem;
        }

        foreach (var name in Required(schema))
        {
            if (!args.TryGetValue(name, out var value) || value.ValueKind == JsonValueKind.Null)
                yield return $"{name}: missing";
        }
    }

    private static string? Check(JsonElement schema, JsonElement value, string path)
    {
        var types = Types(schema);
        var kind = KindOf(value);
        if (types.Count > 0 && !types.Contains(kind) && !(kind == "integer" && types.Contains("number")))
            return $"{path}: expected {string.Join(" or ", types.Where(t => t != "null"))}, got {(kind == "integer" ? "number" : kind)}";

        switch (value.ValueKind)
        {
            case JsonValueKind.String when schema.TryGetProperty("format", out var format) && format.GetString() == "uuid"
                                           && !Guid.TryParse(value.GetString(), out _):
                return $"{path}: expected an id (a GUID), got \"{value.GetString()}\"";
            case JsonValueKind.Array when schema.TryGetProperty("items", out var items):
                var i = 0;
                foreach (var item in value.EnumerateArray())
                {
                    if (Check(items, item, $"{path}[{i++}]") is { } problem)
                        return problem;
                }
                break;
            case JsonValueKind.Object when schema.TryGetProperty("properties", out var properties):
                foreach (var name in Required(schema))
                {
                    if (!value.TryGetProperty(name, out var member) || member.ValueKind == JsonValueKind.Null)
                        return $"{path}.{name}: missing";
                }
                foreach (var member in value.EnumerateObject())
                {
                    if (properties.TryGetProperty(member.Name, out var property) && Check(property, member.Value, $"{path}.{member.Name}") is { } problem)
                        return problem;
                }
                break;
        }
        return null;
    }

    private static List<string> Types(JsonElement schema) =>
        !schema.TryGetProperty("type", out var type) ? []
        : type.ValueKind == JsonValueKind.Array ? type.EnumerateArray().Select(t => t.GetString() ?? "").ToList()
        : [type.GetString() ?? ""];

    private static IEnumerable<string> Required(JsonElement schema) =>
        schema.TryGetProperty("required", out var required) && required.ValueKind == JsonValueKind.Array
            ? required.EnumerateArray().Select(r => r.GetString() ?? "")
            : [];

    private static string KindOf(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => "string",
        JsonValueKind.Number => value.TryGetInt64(out _) ? "integer" : "number",
        JsonValueKind.True or JsonValueKind.False => "boolean",
        JsonValueKind.Array => "array",
        JsonValueKind.Object => "object",
        _ => "null",
    };

    private static CallToolResult ArgumentsNotRead(string? tool, string? problem) => new()
    {
        IsError = true,
        Content =
        [
            new TextContentBlock
            {
                Text = $"The arguments for {tool ?? "the tool"} could not be read" + (problem is null ? "" : $" (at {problem})") +
                       ". Check each name and type against the tool's input schema: ids and other text in quotes, numbers " +
                       "and true/false without quotes, lists as JSON arrays, objects with their named fields, and no " +
                       "arguments the tool does not have. Correct them and call again.",
            },
        ],
    };
}
