using Fdd.Core.Abstractions;
using Fdd.Core.Integrations;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Connections.Queries.ListConnections;

internal sealed class ListConnectionsHandler(FddDbContext db, ICurrentUser user) : IQueryHandler<ListConnectionsQuery, IReadOnlyList<ConnectionView>>
{
    public async Task<IReadOnlyList<ConnectionView>> Handle(ListConnectionsQuery query, CancellationToken ct)
    {
        var connections = await db.ExternalConnections.AsNoTracking()
            .Where(c => c.ProjectId == user.ProjectId)
            .OrderBy(c => c.Name)
            .Select(c => new { c.Id, c.Name, c.ServiceType, c.BaseUrl, c.AuthType, HasCredentials = c.EncryptedCredentials != "", c.SyncMapping, c.NotificationRules })
            .ToListAsync(ct);
        var ids = connections.Select(c => c.Id).ToList();

        var links = await (
                from m in db.ExternalSyncMap.AsNoTracking()
                join w in db.WorkItems.AsNoTracking() on m.WorkItemId equals w.Id
                where ids.Contains(m.ConnectionId)
                where !m.IsExcluded
                select new { m.Id, m.ConnectionId, m.WorkItemId, w.Title, m.ExternalId, m.IsMissingExternally, m.FailureCount, m.LastFailure, m.LastFailureAt })
            .ToListAsync(ct);

        return connections.Select(c => new ConnectionView(
                c.Id, c.Name, c.ServiceType, c.BaseUrl, c.AuthType, c.HasCredentials,
                c.SyncMapping is null ? null : SyncMapping.Parse(c.SyncMapping).Mapping,
                c.NotificationRules is null ? null : NotificationRules.Parse(c.NotificationRules).Rules,
                links.Count(l => l.ConnectionId == c.Id),
                links.Where(l => l.ConnectionId == c.Id && (l.IsMissingExternally || l.FailureCount > 0))
                    .Select(l => new SyncProblem(l.Id, l.WorkItemId, l.Title, l.ExternalId, l.IsMissingExternally, l.LastFailure, l.LastFailureAt))
                    .ToList()))
            .ToList();
    }
}
