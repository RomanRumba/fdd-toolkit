using Fdd.Core.Abstractions;
using Fdd.Core.Domain.WorkItems;

namespace Fdd.Core.Features.WorkItems.Queries.GetWorkItem;

/// <summary>A compact summary of a work item. Full sections are separate queries, to keep tool results small.</summary>
public sealed record GetWorkItemQuery(Guid WorkItemId) : IQuery<Result<WorkItemSummary>>;

public sealed record WorkItemSummary(
    Guid Id,
    string Ref,
    WorkItemType Type,
    string Title,
    WorkItemStatus Status,
    Guid AuthorId,
    Guid? RelatedFeatureId,
    int? Priority,
    Severity? Severity,
    bool TouchesCoreSystem,
    bool IsStale,
    string? FeatureFilePath,
    Guid? ClaimedById,
    DateTime? ClaimExpiresAt,
    int ApprovalRound,
    int ApprovalsApproved,
    int ApprovalsRejected,
    int ApprovalsPending,
    IReadOnlyList<WorkItemStatus> AllowedNextStatuses,
    IReadOnlyList<Rejection> Rejections,
    int? LatestVersion = null,
    int? ApprovedVersion = null,
    IReadOnlyList<Rejection>? PreviousRoundRejections = null,
    string? DeliveredIn = null,
    bool? AnalyzeNow = null);

/// <remarks>
/// <see cref="WorkItemSummary.PreviousRoundRejections"/>: the rejections of the round before this one, so an approver of an
/// updated feature can check that the change answers them. Empty when there were none.
/// <see cref="WorkItemSummary.DeliveredIn"/>: the pull request or commit of a feature built outside the toolkit.
/// <see cref="WorkItemSummary.AnalyzeNow"/>: true when the caller's agent analyzes this approved feature now, without being
/// asked (analysis.automatic); else null.
/// </remarks>
/// <summary>A rejection in the current approval round, with its reason, so the author knows what to change.</summary>
public sealed record Rejection(string By, string Reason);
