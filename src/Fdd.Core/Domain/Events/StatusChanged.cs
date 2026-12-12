using Fdd.Core.Domain.WorkItems;

namespace Fdd.Core.Domain.Events;

public sealed record StatusChanged(
    Guid WorkItemId,
    Guid ProjectId,
    WorkItemStatus? From,
    WorkItemStatus To,
    Guid ChangedById) : IDomainEvent;
