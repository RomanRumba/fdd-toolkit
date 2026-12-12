using Fdd.Core.Abstractions;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Connections.Commands.RemoveConnection;

internal sealed class RemoveConnectionHandler(FddDbContext db, ICurrentUser user) : ICommandHandler<RemoveConnectionCommand, Result>
{
    public async Task<Result> Handle(RemoveConnectionCommand command, CancellationToken ct)
    {
        var connection = await db.ExternalConnections.SingleOrDefaultAsync(c => c.Id == command.ConnectionId && c.ProjectId == user.ProjectId, ct);
        if (connection is null)
            return Error.NotFound($"No connection {command.ConnectionId} in this project.");

        var linked = await db.ExternalSyncMap.CountAsync(m => m.ConnectionId == connection.Id, ct);
        if (linked > 0)
            return Error.Conflict($"{linked} work item(s) are linked through {connection.Name}. Keep it, or unlink them first.");
        if (await db.Attachments.AnyAsync(a => a.ConnectionId == connection.Id, ct))
            return Error.Conflict($"Attachments are stored through {connection.Name}.");

        db.ExternalConnections.Remove(connection);
        return Result.Ok();
    }
}
