using System.Text.Json;
using System.Text.Json.Serialization;
using Fdd.Core.Abstractions;
using ModelContextProtocol.Protocol;

namespace Fdd.Mcp.Tools;

/// <summary>
/// Turns Core results into MCP tool results: compact JSON on success; on a refusal, IsError with
/// the kind and the rule's message, so the agent can tell the user why.
/// </summary>
internal static class ToolResults
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        // Results go to an agent, never into HTML: keep "+", "<" and non-ASCII text readable and short.
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
    };

    public static CallToolResult Ok(object value) => new()
    {
        Content = [new TextContentBlock { Text = JsonSerializer.Serialize(value, Json) }],
    };

    public static CallToolResult Fail(Error error) => new()
    {
        IsError = true,
        Content = [new TextContentBlock { Text = $"{error.Kind}: {error.Message}" }],
    };

    public static CallToolResult From<T>(Result<T> result) => result.IsSuccess ? Ok(result.Value!) : Fail(result.Error);
}
