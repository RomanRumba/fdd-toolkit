using System.Text.Json;
using Fdd.Core.Abstractions;
using Fdd.Core.Outbox;
using Fdd.Core.Outbox.Handlers;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Connections.Commands.ResolveMissingExternal;

internal sealed class ResolveMissingExternalHandler(FddDbContext db, ICurrentUser user) : ICommandHandler<ResolveMissingExternalCommand, Result>
{
    public async Task<Result> Handle(ResolveMissingExternalCommand command, CancellationToken ct)
    {
        var link = await (
                from m in db.ExternalSyncMap
                join c in db.ExternalConnections on m.ConnectionId equals c.Id
                where m.Id == command.LinkId && c.ProjectId == user.ProjectId
                select m)
            .SingleOrDefaultAsync(ct);
        if (link is null)
            return Error.NotFound($"No external link {command.LinkId} in this project.");
        if (!link.IsMissingExternally || link.IsExcluded)
            return Error.Conflict("There is nothing to decide: the external item is not missing, or it was already left out.");

        if (command.Recreate)
        {
            // Forget the dead link; the next sync creates a new external item.
            db.ExternalSyncMap.Remove(link);
            db.OutboxMessages.Add(new OutboxMessage(user.ProjectId, SyncExternalItemHandler.SyncRequested,
                JsonSerializer.Serialize(new { workItemId = link.WorkItemId })));
        }
        else
        {
            // Keep the link so the item is never pushed to this tracker again, and stop reporting it.
            link.Exclude();
        }
        return Result.Ok();
    }
}
