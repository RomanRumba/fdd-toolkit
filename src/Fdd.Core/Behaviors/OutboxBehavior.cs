using System.Text.Json;
using System.Text.Json.Serialization;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain;
using Fdd.Core.Outbox;
using Fdd.Core.Persistence;

namespace Fdd.Core.Behaviors;

/// <summary>
/// After the handler succeeds, turns the domain events raised on tracked aggregates into outbox rows.
/// Runs inside the transaction behavior, so the rows are saved together with the change.
/// </summary>
internal sealed class OutboxBehavior<TCommand, TResult>(FddDbContext db) : IPipelineBehavior<TCommand, TResult>
    where TCommand : ICommand<TResult>
    where TResult : Result, IFailable<TResult>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public async Task<TResult> Handle(TCommand command, HandlerDelegate<TResult> next, CancellationToken ct)
    {
        var result = await next();
        if (!result.IsSuccess)
            return result;

        var aggregates = db.ChangeTracker.Entries<AggregateRoot>()
            .Select(e => e.Entity)
            .Where(a => a.DomainEvents.Count > 0)
            .ToList();

        foreach (var aggregate in aggregates)
        {
            foreach (var domainEvent in aggregate.DomainEvents)
            {
                var type = domainEvent.GetType();
                db.OutboxMessages.Add(new OutboxMessage(domainEvent.ProjectId, type.Name, JsonSerializer.Serialize(domainEvent, type, Json)));
            }
            aggregate.ClearDomainEvents();
        }

        return result;
    }
}
