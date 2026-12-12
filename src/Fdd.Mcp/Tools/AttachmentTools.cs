using System.ComponentModel;
using Fdd.Core.Abstractions;
using Fdd.Core.Features.Attachments.Commands.AddAttachment;
using Fdd.Core.Features.Attachments.Commands.RemoveAttachment;
using Fdd.Core.Features.Attachments.Queries.ListAttachments;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Fdd.Mcp.Tools;

/// <summary>
/// Files kept outside the database, in the project's attachments folder or share. The server decides where a file
/// goes and keeps the record; the agent copies and deletes the files itself, because in team mode the server cannot
/// reach the user's machine.
/// </summary>
[McpServerToolType]
public sealed class AttachmentTools(IDispatcher dispatcher)
{
    [McpServerTool(Name = "add_attachment", Title = "Attach a file to a work item")]
    [Description(
        "Records a screenshot, diagram, log or other file for an open feature or bug, and returns copyTo: the path in " +
        "the project's attachments folder or share. Then copy the file there yourself (create the folder if needed) " +
        "and confirm with list_attachments. Describe what the file shows in words (the screen, the error text, the " +
        "steps); also write the important part into the feature or bug text, so it reads without the file. " +
        "Fails if no attachments folder is set up; tell the user how to add one.")]
    public async Task<CallToolResult> AddAttachment(
        [Description("The work item id.")] Guid workItemId,
        [Description("The file's name, e.g. checkout-error.png. A path is reduced to its file name.")] string fileName,
        [Description("What the file shows, in words.")] string description,
        [Description("The MIME type, e.g. image/png. Default: from the file extension.")] string? contentType = null,
        [Description("The file-share connection's name, when there are several.")] string? connection = null,
        CancellationToken ct = default)
    {
        var added = await dispatcher.Send(new AddAttachmentCommand(workItemId, fileName, description, contentType, connection), ct);
        return added.IsSuccess
            ? ToolResults.Ok(new
            {
                attachmentId = added.Value.AttachmentId,
                added.Value.FileName,
                added.Value.ContentType,
                added.Value.CopyTo,
                next = "Copy the file to copyTo now; the record exists, the file does not yet.",
            })
            : ToolResults.Fail(added.Error);
    }

    [McpServerTool(Name = "list_attachments", Title = "List a work item's attachments", ReadOnly = true, Idempotent = true)]
    [Description(
        "A work item's attachments, oldest first: file name, what it shows, who added it, and its path in the " +
        "attachments folder or share. onDisk says whether the server sees the file; it is null when the server cannot " +
        "reach the share (usual in team mode), then check the path yourself.")]
    public async Task<CallToolResult> ListAttachments(
        [Description("The work item id.")] Guid workItemId,
        CancellationToken ct = default) =>
        ToolResults.From(await dispatcher.Query(new ListAttachmentsQuery(workItemId), ct));

    [McpServerTool(Name = "remove_attachment", Title = "Remove an attachment", Destructive = true)]
    [Description(
        "Removes an attachment's record from an open work item and returns its path; then delete the file there. " +
        "Allowed for the person who added it, a developer or the project owner. Archived work items keep theirs.")]
    public async Task<CallToolResult> RemoveAttachment(
        [Description("The attachment id, from list_attachments.")] Guid attachmentId,
        CancellationToken ct = default)
    {
        var removed = await dispatcher.Send(new RemoveAttachmentCommand(attachmentId), ct);
        return removed.IsSuccess
            ? ToolResults.Ok(new { removed.Value.AttachmentId, removed.Value.FileName, deleteFile = removed.Value.Path })
            : ToolResults.Fail(removed.Error);
    }
}
