using System.ComponentModel;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.Approvals.Commands.CloseAsRejected;
using Fdd.Core.Features.Approvals.Commands.RecordDecision;
using Fdd.Core.Features.WorkItems.Queries.GetWorkItem;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Fdd.Mcp.Tools;

[McpServerToolType]
public sealed class ApprovalTools(IDispatcher dispatcher)
{
    [McpServerTool(Name = "record_decision", Title = "Approve or reject a feature")]
    [Description(
        "Records your decision on a feature waiting for approval. You can change your vote while the round is open. " +
        "A rejection needs a reason and blocks acceptance until it is changed. " +
        "When the project's approval rules are met, the feature is accepted in the same step; the result shows its status. " +
        "With analyzeNow: true, analyze it now (the analyze skill, \"Automatic start\").")]
    public async Task<CallToolResult> RecordDecision(
        [Description("The work item id.")] Guid workItemId,
        [Description("'approve' or 'reject'.")] string decision,
        [Description("Why. Required when rejecting.")] string? reason = null,
        CancellationToken ct = default)
    {
        ApprovalDecision? parsed = decision?.Trim().ToLowerInvariant() switch
        {
            "approve" or "approved" => ApprovalDecision.Approved,
            "reject" or "rejected" => ApprovalDecision.Rejected,
            _ => null,
        };
        if (parsed is null)
            return ToolResults.Fail(Error.Invalid("The decision is 'approve' or 'reject'."));

        var recorded = await dispatcher.Send(new RecordDecisionCommand(workItemId, parsed.Value, reason), ct);
        return recorded.IsSuccess
            ? ToolResults.From(await dispatcher.Query(new GetWorkItemQuery(workItemId), ct))
            : ToolResults.Fail(recorded.Error);
    }

    [McpServerTool(Name = "close_as_rejected", Title = "Close a feature as rejected", Destructive = true)]
    [Description(
        "Makes a standing rejection final. Only the author or a project owner can do this. " +
        "The feature stays on record but cannot be reopened; a new idea becomes a new feature.")]
    public async Task<CallToolResult> CloseAsRejected(
        [Description("The work item id.")] Guid workItemId,
        [Description("Why the feature is closed.")] string reason,
        CancellationToken ct)
    {
        var closed = await dispatcher.Send(new CloseAsRejectedCommand(workItemId, reason), ct);
        return closed.IsSuccess
            ? ToolResults.From(await dispatcher.Query(new GetWorkItemQuery(workItemId), ct))
            : ToolResults.Fail(closed.Error);
    }
}
