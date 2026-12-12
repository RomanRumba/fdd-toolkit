using Fdd.Core.Domain.WorkItems;

namespace Fdd.Core.Domain.Events;

/// <summary>An approver approved or rejected. The author is notified.</summary>
public sealed record ApprovalDecisionRecorded(
    Guid WorkItemId,
    Guid ProjectId,
    Guid DecidedById,
    ApprovalDecision Decision,
    string? Reason) : IDomainEvent;
