using Fdd.Core.Abstractions;

namespace Fdd.Core.Features.Attachments.Commands.AddAttachment;

/// <summary>
/// Records a file (screenshot, diagram, log) attached to a work item and says where to put it. The file itself goes
/// into the project's attachments folder or share, never the database; the caller copies it to <c>CopyTo</c>.
/// Anyone in the project can attach to an open work item. The description says what the file shows.
/// </summary>
public sealed record AddAttachmentCommand(
    Guid WorkItemId,
    string FileName,
    string Description,
    string? ContentType = null,
    string? Connection = null) : ICommand<Result<AddedAttachment>>;

public sealed record AddedAttachment(Guid AttachmentId, string FileName, string ContentType, string Location, string CopyTo, string Connection);
