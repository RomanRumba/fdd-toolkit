using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Integrations;
using Fdd.Core.Integrations;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Connections.Commands.SetNotificationRules;

internal sealed class SetNotificationRulesHandler(FddDbContext db, ICurrentUser user) : ICommandHandler<SetNotificationRulesCommand, Result>
{
    public async Task<Result> Handle(SetNotificationRulesCommand command, CancellationToken ct)
    {
        var connections = await db.ExternalConnections.Where(c => c.ProjectId == user.ProjectId).ToListAsync(ct);
        var connection = connections.SingleOrDefault(c => c.Id == command.ConnectionId);
        if (connection is null)
            return Error.NotFound($"No connection {command.ConnectionId} in this project.");

        if (string.IsNullOrWhiteSpace(command.RulesJson))
        {
            connection.SetNotificationRules(null);
            return Result.Ok();
        }
        if (!ServiceTypes.Channels.Contains(connection.ServiceType))
            return Error.Invalid($"{connection.Name} is a {connection.ServiceType} connection; notifications go through a channel such as Slack.");

        var (rules, problem) = NotificationRules.Parse(command.RulesJson);
        if (problem is not null)
            return Error.Invalid(problem);

        // One active channel per project.
        foreach (var other in connections.Where(c => c.Id != connection.Id))
            other.SetNotificationRules(null);
        connection.SetNotificationRules(rules!.ToJson());
        return Result.Ok();
    }
}
