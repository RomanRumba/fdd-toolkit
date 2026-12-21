using System.ComponentModel;
using Fdd.Core.Abstractions;
using Fdd.Core.Features.CodeSync.Commands.RecordCodeSync;
using Fdd.Core.Features.CodeSync.Commands.RecordDeliveredFeature;
using Fdd.Core.Features.CodeSync.Queries.GetCodeSync;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Fdd.Mcp.Tools;

/// <summary>Keeps the records in step with a codebase that also changes outside the toolkit (/sync-code).</summary>
[McpServerToolType]
public sealed class CodeSyncTools(IDispatcher dispatcher)
{
    [McpServerTool(Name = "get_code_sync", Title = "Last synced commit", ReadOnly = true, Idempotent = true)]
    [Description(
        "The commit of the codebase that the records are up to date with, its branch, who synced it and when. " +
        "synced is false when nobody ran /sync-code yet.")]
    public async Task<CallToolResult> GetCodeSync(CancellationToken ct = default) =>
        ToolResults.From(await dispatcher.Query(new GetCodeSyncQuery(), ct));

    [McpServerTool(Name = "record_code_sync", Title = "Record a synced commit")]
    [Description(
        "The last step of /sync-code, when everything up to this commit is recorded and the user agrees: the next sync " +
        "starts after it. Refused when someone else synced meanwhile. Humans only: senior developers and project owners.")]
    public async Task<CallToolResult> RecordCodeSync(
        [Description("The full commit id, from git rev-parse.")] string commit,
        [Description("The branch, e.g. main.")] string branch,
        [Description("What the sync changed in the records, in a few lines, and what was left out.")] string summary,
        [Description("The commit from get_code_sync that this sync started from. Leave out the first time.")] string? previousCommit = null,
        CancellationToken ct = default)
    {
        var recorded = await dispatcher.Send(new RecordCodeSyncCommand(commit, branch, summary, previousCommit), ct);
        return recorded.IsSuccess ? ToolResults.From(await dispatcher.Query(new GetCodeSyncQuery(), ct)) : ToolResults.Fail(recorded.Error);
    }

    [McpServerTool(Name = "record_delivered_feature", Title = "Record a feature built outside FDD")]
    [Description(
        "Records a feature whose code is in the codebase already, built without FDD, as completed. Only after the user " +
        "agreed to it. With workItemId, completes a feature FDD knows whose build did not start here. No approval, " +
        "design or review is recorded, because none was done here. Never use it to skip those steps for new work. Link the " +
        "tracker item it came from, so it is not created there again. If the result names a fileToRemove, delete that " +
        "file. Humans only: senior developers and project owners.")]
    public async Task<CallToolResult> RecordDeliveredFeature(
        [Description("The URL of the pull request, or the full commit id, that delivered it.")] string deliveredIn,
        [Description("When it was merged or committed (ISO 8601, with the time zone).")] DateTimeOffset deliveredAt,
        [Description("The write-up, in Markdown: what the code does, why, its rules, and the sources.")] string content,
        [Description("The title, as an action, a result and an object. For a new feature.")] string? title = null,
        [Description("One or two sentences. For a new feature.")] string? description = null,
        [Description("The feature FDD knows already, when the code delivers it.")] Guid? workItemId = null,
        [Description("The class with the main responsibility.")] Guid? ownerClassId = null,
        [Description("Every class the code touches.")] Guid[]? touchedClassIds = null,
        [Description("The feature set it belongs to. It cannot be changed later.")] Guid? featureSetId = null,
        [Description("The tracker connection, when it came from a tracker item.")] Guid? externalConnectionId = null,
        [Description("The item's id in that tracker, e.g. 1234, owner/repo#12 or SHOP-12.")] string? externalId = null,
        CancellationToken ct = default) =>
        ToolResults.From(await dispatcher.Send(new RecordDeliveredFeatureCommand(deliveredIn, deliveredAt.UtcDateTime, content, title, description,
            workItemId, ownerClassId, touchedClassIds, featureSetId, externalConnectionId, externalId), ct));
}
