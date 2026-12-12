using System.ComponentModel;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Schema;
using Fdd.Core.Features.Schema.Commands.MarkApplied;
using Fdd.Core.Features.Schema.Queries.ListSchemaChanges;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Fdd.Mcp.Tools;

[McpServerToolType]
public sealed class SchemaTools(IDispatcher dispatcher)
{
    [McpServerTool(Name = "list_schema_changes", Title = "List schema changes", ReadOnly = true, Idempotent = true)]
    [Description(
        "The project's schema change log, with the work item behind each change. By default the changes not yet " +
        "applied (pending and confirmed): read these before proposing new ones, build on them, and record the work " +
        "items you build on as dependencies.")]
    public async Task<CallToolResult> ListSchemaChanges(
        [Description("Only changes on these classes.")] Guid[]? classIds = null,
        [Description("Statuses to include: 'pending', 'confirmed', 'applied', 'discarded'. Default: pending and confirmed.")] string[]? statuses = null,
        CancellationToken ct = default)
    {
        var parsed = new List<SchemaChangeStatus>();
        foreach (var status in statuses ?? [])
        {
            if (!Enum.TryParse<SchemaChangeStatus>(status?.Trim(), ignoreCase: true, out var s) || int.TryParse(status, out _))
                return ToolResults.Fail(Error.Invalid("A status is 'pending', 'confirmed', 'applied' or 'discarded'."));
            parsed.Add(s);
        }
        return ToolResults.Ok(await dispatcher.Query(new ListSchemaChangesQuery(classIds, parsed), ct));
    }

    [McpServerTool(Name = "mark_schema_change_applied", Title = "Mark a schema change applied", Idempotent = true)]
    [Description(
        "Records that a confirmed schema change was applied to the real database. The toolkit never applies changes: " +
        "only call this after a developer or DBA admin says they applied it. When the project requires DBA sign-off, " +
        "only a DBA admin can mark a large (off-hours) change applied.")]
    public async Task<CallToolResult> MarkSchemaChangeApplied(
        [Description("The schema change id.")] Guid schemaChangeId,
        CancellationToken ct = default)
    {
        var applied = await dispatcher.Send(new MarkAppliedCommand(schemaChangeId), ct);
        return applied.IsSuccess ? ToolResults.Ok(new { schemaChangeId, status = "Applied" }) : ToolResults.Fail(applied.Error);
    }
}
