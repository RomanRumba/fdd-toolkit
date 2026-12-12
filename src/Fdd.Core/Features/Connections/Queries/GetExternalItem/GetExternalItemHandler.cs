using Fdd.Core.Abstractions;
using Fdd.Core.Integrations;
using Fdd.Core.Persistence;
using Fdd.Core.Security;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Connections.Queries.GetExternalItem;

internal sealed class GetExternalItemHandler(
    FddDbContext db, ICurrentUser user, IEnumerable<IExternalTracker> trackers, CredentialProtector protector)
    : IQueryHandler<GetExternalItemQuery, Result<ExternalIssue>>
{
    public async Task<Result<ExternalIssue>> Handle(GetExternalItemQuery query, CancellationToken ct)
    {
        var connection = await db.ExternalConnections.AsNoTracking()
            .SingleOrDefaultAsync(c => c.Id == query.ConnectionId && c.ProjectId == user.ProjectId, ct);
        if (connection is null)
            return Error.NotFound($"No connection {query.ConnectionId} in this project.");
        var tracker = trackers.FirstOrDefault(t => t.ServiceType == connection.ServiceType);
        if (tracker is null)
            return Error.Invalid($"{connection.Name} is not an issue tracker.");
        if (string.IsNullOrWhiteSpace(query.ExternalId))
            return Error.Invalid("Give the item's id in the tracker.");

        try
        {
            var credentials = connection.EncryptedCredentials.Length == 0 ? null : protector.Unprotect(connection.EncryptedCredentials);
            return await tracker.GetAsync(new TrackerConnection(connection.BaseUrl, connection.AuthType, credentials), query.ExternalId.Trim(), ct);
        }
        catch (ExternalItemMissingException)
        {
            return Error.NotFound($"{connection.Name} has no item {query.ExternalId}.");
        }
        catch (Exception e) when (e is ExternalSyncException or CredentialException)
        {
            return Error.Conflict(e.Message);
        }
    }
}
