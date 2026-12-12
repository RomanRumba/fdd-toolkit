using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Integrations;
using Fdd.Core.Integrations;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Connections.Commands.SetSyncMapping;

internal sealed class SetSyncMappingHandler(FddDbContext db, ICurrentUser user) : ICommandHandler<SetSyncMappingCommand, Result>
{
    public async Task<Result> Handle(SetSyncMappingCommand command, CancellationToken ct)
    {
        var connection = await db.ExternalConnections.SingleOrDefaultAsync(c => c.Id == command.ConnectionId && c.ProjectId == user.ProjectId, ct);
        if (connection is null)
            return Error.NotFound($"No connection {command.ConnectionId} in this project.");

        if (string.IsNullOrWhiteSpace(command.MappingJson))
        {
            connection.SetSyncMapping(null);
            return Result.Ok();
        }
        if (!ServiceTypes.Trackers.Contains(connection.ServiceType))
            return Error.Invalid($"{connection.Name} is a {connection.ServiceType} connection; only issue trackers sync work items.");

        var (mapping, problem) = SyncMapping.Parse(command.MappingJson);
        if (problem is not null)
            return Error.Invalid(problem);

        connection.SetSyncMapping(mapping!.ToJson()); // stored in one normalized form
        return Result.Ok();
    }
}
