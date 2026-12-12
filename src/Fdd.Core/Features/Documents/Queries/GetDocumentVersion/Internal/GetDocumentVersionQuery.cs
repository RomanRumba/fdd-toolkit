using Fdd.Core.Abstractions;

namespace Fdd.Core.Features.Documents.Queries.GetDocumentVersion;

/// <summary>A saved version of a work item's document: the latest unless a version is given.</summary>
public sealed record GetDocumentVersionQuery(Guid WorkItemId, int? Version = null) : IQuery<Result<DocumentVersion>>;

public sealed record DocumentVersion(
    Guid WorkItemId,
    int Version,
    int LatestVersion,
    int? ApprovedVersion,
    string Content,
    DateTime SavedAt,
    bool IsApprovedVersion,
    bool IsFinal,
    DocumentChanges? ChangesForApproval = null);
