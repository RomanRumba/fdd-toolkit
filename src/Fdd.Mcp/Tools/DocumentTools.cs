using System.ComponentModel;
using Fdd.Core.Abstractions;
using Fdd.Core.Features.Documents.Queries.GetDocumentVersion;
using Fdd.Core.Features.WorkItems.Commands.SaveDraft;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Fdd.Mcp.Tools;

[McpServerToolType]
public sealed class DocumentTools(IDispatcher dispatcher)
{
    [McpServerTool(Name = "save_draft", Title = "Save a feature's draft", Idempotent = true)]
    [Description(
        "Saves the full write-up of a draft feature (Markdown) as a new version in the database; no file is " +
        "written to the repo. Save after each block of interview answers so the interview can be paused and " +
        "resumed. Send the whole document each time, not a diff. Saving unchanged content adds no version. " +
        "Only the author can save, and only while the feature is a draft.")]
    public async Task<CallToolResult> SaveDraft(
        [Description("The work item id.")] Guid workItemId,
        [Description("The complete draft document, in Markdown.")] string content,
        CancellationToken ct = default)
    {
        var saved = await dispatcher.Send(new SaveDraftCommand(workItemId, content), ct);
        return saved.IsSuccess
            ? ToolResults.Ok(new { workItemId, version = saved.Value })
            : ToolResults.Fail(saved.Error);
    }

    [McpServerTool(Name = "get_document", Title = "Read a work item's document", ReadOnly = true, Idempotent = true)]
    [Description(
        "Reads a saved version of a work item's document: the latest unless a version is given. " +
        "Use it to resume an interview, or to read a similar rejected feature in full. For a feature that waits for " +
        "approval again, the latest version also has changesForApproval: a line diff since the approved version (or " +
        "the previous one, when none was approved yet), so an approver reads what changed first.")]
    public async Task<CallToolResult> GetDocument(
        [Description("The work item id.")] Guid workItemId,
        [Description("A version number; omit for the latest.")] int? version = null,
        CancellationToken ct = default) =>
        ToolResults.From(await dispatcher.Query(new GetDocumentVersionQuery(workItemId, version), ct));
}
