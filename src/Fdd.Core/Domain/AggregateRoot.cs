using System.ComponentModel.DataAnnotations.Schema;
using Fdd.Core.Domain.Events;

namespace Fdd.Core.Domain;

/// <summary>An entity that owns a consistency boundary and raises domain events.</summary>
public abstract class AggregateRoot : Entity
{
    private readonly List<IDomainEvent> _domainEvents = [];

    [NotMapped]
    public IReadOnlyList<IDomainEvent> DomainEvents => _domainEvents;

    protected void Raise(IDomainEvent domainEvent) => _domainEvents.Add(domainEvent);

    public void ClearDomainEvents() => _domainEvents.Clear();
}
