using Fdd.Core.Abstractions;

namespace Fdd.Core.Features.Attachments.Queries.ListAttachments;

/// <summary>A work item's attachments, oldest first, with what each shows and where its file is.</summary>
public sealed record ListAttachmentsQuery(Guid WorkItemId) : IQuery<Result<IReadOnlyList<AttachmentView>>>;

/// <param name="OnDisk">Whether the server sees the file; null when the server cannot reach the share (usual in team mode).</param>
public sealed record AttachmentView(
    Guid Id,
    string FileName,
    string ContentType,
    string Description,
    string? AddedBy,
    DateTime AddedAt,
    string Connection,
    string Path,
    bool? OnDisk);
