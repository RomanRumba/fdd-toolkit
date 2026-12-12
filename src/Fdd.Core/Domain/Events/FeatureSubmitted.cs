using Fdd.Core.Domain.WorkItems;

namespace Fdd.Core.Domain.Events;

/// <summary>A feature was submitted (or resubmitted) for approval. The approvers are notified.</summary>
public sealed record FeatureSubmitted(
    Guid WorkItemId,
    Guid ProjectId,
    int Round,
    IReadOnlyList<ApproverRef> Approvers) : IDomainEvent;
