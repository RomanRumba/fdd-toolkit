using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Integrations;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Bugs.Commands.ReportBug;

internal sealed class ReportBugHandler(FddDbContext db, ICurrentUser user) : ICommandHandler<ReportBugCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(ReportBugCommand command, CancellationToken ct)
    {
        if (command.RelatedFeatureId is { } featureId
            && !await db.WorkItems.AnyAsync(w => w.Id == featureId && w.ProjectId == user.ProjectId && w.Type == WorkItemType.Feature, ct))
            return Error.NotFound($"No feature {featureId} in this project.");

        if (command.ExternalConnectionId is { } connectionId)
        {
            if (!await db.ExternalConnections.AnyAsync(c => c.Id == connectionId && c.ProjectId == user.ProjectId, ct))
                return Error.NotFound($"No connection {connectionId} in this project.");
            var externalId = command.ExternalId!.Trim();
            var reported = await (
                    from m in db.ExternalSyncMap
                    join w in db.WorkItems on m.WorkItemId equals w.Id
                    where m.ConnectionId == connectionId && m.ExternalId == externalId
                    select new { w.Id, w.Title })
                .FirstOrDefaultAsync(ct);
            if (reported is not null)
                return Error.Conflict($"That tracker item is already linked to \"{reported.Title}\" ({reported.Id}).");
        }

        var bug = WorkItem.ReportBug(user.ProjectId, user.PersonId, command.Title, command.Summary ?? "", command.Report,
            command.Severity, command.RelatedFeatureId);
        db.WorkItems.Add(bug);
        if (command.ExternalConnectionId is { } connection)
            db.ExternalSyncMap.Add(new ExternalSyncMap(bug.Id, connection, command.ExternalId!.Trim()));
        return bug.Id;
    }
}
