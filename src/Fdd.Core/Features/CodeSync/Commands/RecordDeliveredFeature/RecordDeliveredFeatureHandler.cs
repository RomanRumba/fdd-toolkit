using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Integrations;
using Fdd.Core.Domain.Schema;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.Analysis.Queries.GetAnalysis;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.CodeSync.Commands.RecordDeliveredFeature;

internal sealed class RecordDeliveredFeatureHandler(FddDbContext db, ICurrentUser user, TimeProvider clock)
    : ICommandHandler<RecordDeliveredFeatureCommand, Result<DeliveredFeature>>
{
    public async Task<Result<DeliveredFeature>> Handle(RecordDeliveredFeatureCommand command, CancellationToken ct)
    {
        var classIds = (command.TouchedClassIds ?? []).Concat(command.OwnerClassId is { } owner ? [owner] : []).Distinct().ToList();
        var known = await db.ClassProfiles.Where(c => c.ProjectId == user.ProjectId && classIds.Contains(c.Id)).Select(c => c.Id).ToListAsync(ct);
        if (classIds.Except(known).ToList() is { Count: > 0 } unknown)
            return Error.NotFound($"No class {string.Join(", ", unknown)} in this project.");
        if (command.FeatureSetId is { } set && !await db.FeatureSets.AnyAsync(s => s.Id == set && s.ProjectId == user.ProjectId, ct))
            return Error.NotFound($"No feature set {set} in this project.");
        if (command.ExternalConnectionId is { } connectionId && await LinkProblem(connectionId, command.ExternalId!.Trim(), command.WorkItemId, ct) is { } problem)
            return problem;

        var now = clock.GetUtcNow().UtcDateTime;
        var delivery = new Delivery(command.DeliveredIn, command.DeliveredAt.ToUniversalTime(), command.Content, command.OwnerClassId, classIds);
        WorkItem item;
        string? file = null;
        if (command.WorkItemId is { } id)
        {
            var existing = await db.WorkItems
                .AsSplitQuery() // one query per collection: rows do not multiply
                .Include(w => w.Classes)
                .Include(w => w.Documents.OrderByDescending(d => d.Version).Take(1))
                .SingleOrDefaultAsync(w => w.Id == id && w.ProjectId == user.ProjectId, ct);
            if (existing is null)
                return Error.NotFound($"No work item {id} in this project.");
            item = existing;
            file = item.FeatureFilePath;
            var delivered = item.DeliverOutside(user.PersonId, delivery, command.FeatureSetId, now);
            if (!delivered.IsSuccess)
                return delivered.Error;
        }
        else
        {
            // The same pull request may hold several features, so the title is part of the check.
            var title = command.Title!.Trim();
            var source = command.DeliveredIn.Trim();
            var recorded = await db.WorkItems.AsNoTracking()
                .Where(w => w.ProjectId == user.ProjectId && w.DeliveredIn == source).Select(w => new { w.Id, w.Title }).ToListAsync(ct);
            if (recorded.FirstOrDefault(w => string.Equals(w.Title, title, StringComparison.OrdinalIgnoreCase)) is { } same)
                return Error.Conflict($"\"{same.Title}\" from {source} is recorded already ({WorkItem.RefFor(same.Id)}).");
            var created = WorkItem.RecordDelivered(user.ProjectId, user.PersonId, title, command.Description ?? "", delivery, command.FeatureSetId, now);
            if (!created.IsSuccess)
                return created.Error;
            item = created.Value;
            db.WorkItems.Add(item);
        }

        if (command.ExternalConnectionId is { } connection
            && !await db.ExternalSyncMap.AnyAsync(m => m.WorkItemId == item.Id && m.ConnectionId == connection, ct))
            db.ExternalSyncMap.Add(new ExternalSyncMap(item.Id, connection, command.ExternalId!.Trim()));

        var activated = await db.ActivateEntriesAsync(item.Id, ct);
        var unapplied = await SchemaChangeReader.Read(db, db.SchemaChanges.Where(s => s.WorkItemId == item.Id
            && (s.Status == SchemaChangeStatus.Pending || s.Status == SchemaChangeStatus.Confirmed)), ct);
        return new DeliveredFeature(item.Id, item.Ref, file, activated, unapplied);
    }

    private async Task<Error?> LinkProblem(Guid connectionId, string externalId, Guid? workItemId, CancellationToken ct)
    {
        if (!await db.ExternalConnections.AnyAsync(c => c.Id == connectionId && c.ProjectId == user.ProjectId, ct))
            return Error.NotFound($"No connection {connectionId} in this project.");
        var linked = await (
                from m in db.ExternalSyncMap
                join w in db.WorkItems on m.WorkItemId equals w.Id
                where m.ConnectionId == connectionId && m.ExternalId == externalId && w.Id != workItemId
                select new { w.Id, w.Title, w.Status })
            .FirstOrDefaultAsync(ct);
        return linked is null ? null : Error.Conflict(
            $"That tracker item is already linked to \"{linked.Title}\" ({linked.Id}, {linked.Status}). If the code delivers that feature, give its id as workItemId.");
    }
}
