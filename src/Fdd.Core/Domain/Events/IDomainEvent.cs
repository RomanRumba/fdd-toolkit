namespace Fdd.Core.Domain.Events;

/// <summary>Something that happened. Saved to the outbox in the same transaction as the change.</summary>
public interface IDomainEvent
{
    Guid ProjectId { get; }
}
