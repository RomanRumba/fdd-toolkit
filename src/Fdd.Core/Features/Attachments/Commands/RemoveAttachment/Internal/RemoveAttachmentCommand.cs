using Fdd.Core.Abstractions;

namespace Fdd.Core.Features.Attachments.Commands.RemoveAttachment;

/// <summary>
/// Removes an attachment's record from an open work item. The person who added it, a developer, a senior developer
/// or the project owner may. Returns the file's path, so the caller can delete the file too.
/// </summary>
public sealed record RemoveAttachmentCommand(Guid AttachmentId) : ICommand<Result<RemovedAttachment>>;

public sealed record RemovedAttachment(Guid AttachmentId, string FileName, string Path);
