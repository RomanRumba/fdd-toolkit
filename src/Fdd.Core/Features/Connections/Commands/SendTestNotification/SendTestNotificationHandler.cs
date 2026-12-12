using Fdd.Core.Abstractions;
using Fdd.Core.Integrations;
using Fdd.Core.Persistence;
using Fdd.Core.Security;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Connections.Commands.SendTestNotification;

internal sealed class SendTestNotificationHandler(
    FddDbContext db, ICurrentUser user, IEnumerable<INotificationChannel> channels, CredentialProtector protector)
    : ICommandHandler<SendTestNotificationCommand, Result<string>>
{
    public async Task<Result<string>> Handle(SendTestNotificationCommand command, CancellationToken ct)
    {
        var connection = await db.ExternalConnections.AsNoTracking()
            .SingleOrDefaultAsync(c => c.ProjectId == user.ProjectId && c.NotificationRules != null, ct);
        if (connection is null)
            return Error.Conflict("The project has no notification channel. Set notification rules on a channel connection first.");
        var channel = channels.FirstOrDefault(c => c.ServiceType == connection.ServiceType);
        if (channel is null)
            return Error.Conflict($"Messages cannot be sent through a {connection.ServiceType} connection.");

        var address = await db.MemberSettings
            .Where(m => m.PersonId == user.PersonId && m.ProjectId == user.ProjectId)
            .Select(m => m.NotificationAddress)
            .SingleOrDefaultAsync(ct);
        if (string.IsNullOrWhiteSpace(address))
            return Error.Conflict("You have no notification address in this project. Set yours first (for Slack, your member id).");

        try
        {
            var credentials = connection.EncryptedCredentials.Length == 0 ? null : protector.Unprotect(connection.EncryptedCredentials);
            await channel.SendAsync(new TrackerConnection(connection.BaseUrl, connection.AuthType, credentials), address,
                "This is a test message from the FDD Toolkit. Notifications reach you here.", ct);
        }
        catch (Exception e) when (e is ExternalSyncException or CredentialException)
        {
            return Error.Conflict(e.Message);
        }
        return $"Sent to {address} through {connection.Name}.";
    }
}
