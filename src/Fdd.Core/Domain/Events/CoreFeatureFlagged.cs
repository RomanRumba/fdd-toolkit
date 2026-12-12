namespace Fdd.Core.Domain.Events;

/// <summary>
/// A feature was flagged as touching the core system. The people marked with the core-feature notification flag
/// are told; planning does not wait for them.
/// </summary>
public sealed record CoreFeatureFlagged(
    Guid WorkItemId,
    Guid ProjectId,
    double? Likelihood,
    string? Reasons,
    Guid FlaggedById) : IDomainEvent;
