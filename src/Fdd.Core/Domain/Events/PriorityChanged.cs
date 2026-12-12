namespace Fdd.Core.Domain.Events;

/// <summary>A stakeholder changed a feature's priority. An external tracker, when connected, is updated from this.</summary>
public sealed record PriorityChanged(
    Guid WorkItemId,
    Guid ProjectId,
    int? From,
    int? To,
    Guid ChangedById) : IDomainEvent;
