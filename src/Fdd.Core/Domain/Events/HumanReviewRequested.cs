namespace Fdd.Core.Domain.Events;

/// <summary>
/// The agent panel did not let the work through a review gate on its own: an expert found a change to the hosting
/// infrastructure, a new security risk or a change to the coding structure, or agents failed the panel too often.
/// Human senior developers and project owners are told.
/// </summary>
public sealed record HumanReviewRequested(Guid WorkItemId, Guid ProjectId, string Gate, string Reason, Guid ById) : IDomainEvent;
