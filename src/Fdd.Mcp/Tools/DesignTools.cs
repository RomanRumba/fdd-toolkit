using System.ComponentModel;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Schema;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.Analysis.Commands.SaveAnalysis;
using Fdd.Core.Features.Design.Commands.ReviewDesign;
using Fdd.Core.Features.Design.Commands.SaveDesign;
using Fdd.Core.Features.Design.Queries.GetDesign;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Fdd.Mcp.Tools;

[McpServerToolType]
public sealed class DesignTools(IDispatcher dispatcher)
{
    [McpServerTool(Name = "save_design", Title = "Save a feature's design")]
    [Description(
        "Saves the result of /design, replacing any earlier design: the developer's technical approach (in their words) " +
        "and the ordered task list /build will work through. Give schemaChanges only when the design refines the " +
        "analysis's changes; they then replace its unapplied ones. Moves the feature into design. When the project " +
        "reviews designs, or the feature touches the core system, a senior developer is asked to review it. The design " +
        "section itself (components, data changes, key flows, risks, testing) belongs in the feature file. Developers only.")]
    public async Task<CallToolResult> SaveDesign(
        [Description("The work item id.")] Guid workItemId,
        [Description("The developer's technical approach, in a few sentences.")] string approach,
        [Description("The ordered tasks for /build, each a small, checkable step.")] string[] tasks,
        [Description("Refined schema changes, replacing the analysis's unapplied ones. Omit to keep the analysis's.")] SchemaChangeArg[]? schemaChanges = null,
        CancellationToken ct = default)
    {
        var changes = ParseSchemaChanges(schemaChanges);
        if (!changes.IsSuccess)
            return ToolResults.Fail(changes.Error);

        var saved = await dispatcher.Send(new SaveDesignCommand(workItemId, approach, tasks ?? [], changes.Value), ct);
        return saved.IsSuccess
            ? ToolResults.From(await dispatcher.Query(new GetDesignQuery(workItemId), ct))
            : ToolResults.Fail(saved.Error);
    }

    /// <summary>The refined schema changes, or null when none were given: then the recorded ones stay.</summary>
    internal static Result<List<ProposedSchemaChange>?> ParseSchemaChanges(SchemaChangeArg[]? args)
    {
        if (args is null)
            return (List<ProposedSchemaChange>?)null;
        var changes = new List<ProposedSchemaChange>();
        foreach (var change in args)
        {
            if (!Enum.TryParse<SchemaImpact>(change.Impact?.Trim(), ignoreCase: true, out var impact) || int.TryParse(change.Impact, out _))
                return Error.Invalid("A schema change's impact is 'none', 'small', 'medium' or 'large'.");
            changes.Add(new ProposedSchemaChange(change.ClassId, change.Description ?? "", impact));
        }
        return changes;
    }

    [McpServerTool(Name = "review_design", Title = "Review a feature's design")]
    [Description(
        "A senior developer approves a design, or asks for changes with a reason; the designer then saves a new design. " +
        "Only the decision the reviewer gave you. When self-approval is blocked, the designer cannot review their own. " +
        "Senior developers only.")]
    public async Task<CallToolResult> ReviewDesign(
        [Description("The work item id.")] Guid workItemId,
        [Description("'approve' or 'changes'.")] string decision,
        [Description("What should change. Required when asking for changes.")] string? reason = null,
        CancellationToken ct = default)
    {
        ApprovalDecision? parsed = decision?.Trim().ToLowerInvariant() switch
        {
            "approve" or "approved" => ApprovalDecision.Approved,
            "changes" or "reject" or "rejected" or "request changes" => ApprovalDecision.Rejected,
            _ => null,
        };
        if (parsed is null)
            return ToolResults.Fail(Error.Invalid("The decision is 'approve' or 'changes'."));

        var reviewed = await dispatcher.Send(new ReviewDesignCommand(workItemId, parsed.Value, reason), ct);
        return reviewed.IsSuccess
            ? ToolResults.From(await dispatcher.Query(new GetDesignQuery(workItemId), ct))
            : ToolResults.Fail(reviewed.Error);
    }

    [McpServerTool(Name = "get_design", Title = "Get a feature's design", ReadOnly = true, Idempotent = true)]
    [Description(
        "The design of a feature: the approach, the task list with progress, the review state (state Ready means /build " +
        "can start), and its schema changes.")]
    public async Task<CallToolResult> GetDesign(
        [Description("The work item id.")] Guid workItemId,
        CancellationToken ct = default) =>
        ToolResults.From(await dispatcher.Query(new GetDesignQuery(workItemId), ct));
}
