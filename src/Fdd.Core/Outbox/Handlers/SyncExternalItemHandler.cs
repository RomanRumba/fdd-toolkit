using System.Text.Json;
using Fdd.Core.Domain.Integrations;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Integrations;
using Fdd.Core.Persistence;
using Fdd.Core.Security;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Outbox.Handlers;

/// <summary>
/// Keeps each connected issue tracker in step with a work item. Every change pushes the item's whole current state
/// (title, status, priority), so a failed push heals on the next change. Sync is one way: when the project made the
/// external system the source of truth, nothing is pushed. The item is created in the tracker once it reaches the
/// mapping's starting status. A deleted external item is flagged for a person, never recreated on its own.
/// </summary>
internal sealed class SyncExternalItemHandler(
    FddDbContext db,
    IEnumerable<IExternalTracker> trackers,
    CredentialProtector protector,
    TimeProvider clock) : IOutboxHandler
{
    public const string SyncRequested = "SyncRequested";

    private static readonly HashSet<string> Types = ["PriorityChanged", "StatusChanged", SyncRequested];

    public bool Handles(string messageType) => Types.Contains(messageType);

    public async Task HandleAsync(OutboxMessage message, CancellationToken ct)
    {
        if (message.ProjectId is not { } projectId || ReadWorkItemId(message.Payload) is not { } workItemId)
            return;

        var settings = await db.LoadSettingsAsync(projectId, ct);
        if (settings.ExternalSyncWinner == "external")
            return; // the external system is the source of truth: the toolkit never overwrites it

        // The moment the state is read: a push records it, so events from before it need no push of their own.
        var readAt = clock.GetUtcNow().UtcDateTime;
        var item = await db.WorkItems.AsNoTracking().SingleOrDefaultAsync(w => w.Id == workItemId && w.ProjectId == projectId, ct);
        if (item is null || item.Type != WorkItemType.Feature)
            return;

        var connections = await db.ExternalConnections
            .Where(c => c.ProjectId == projectId && c.SyncMapping != null)
            .ToListAsync(ct);

        var failures = new List<string>();
        foreach (var connection in connections)
        {
            var tracker = trackers.FirstOrDefault(t => t.ServiceType == connection.ServiceType);
            var (mapping, _) = SyncMapping.Parse(connection.SyncMapping!);
            if (tracker is null || mapping is null)
                continue;

            var link = await db.ExternalSyncMap.SingleOrDefaultAsync(m => m.WorkItemId == item.Id && m.ConnectionId == connection.Id, ct);
            if (link?.IsMissingExternally == true)
                continue; // waiting for a person to decide
            if (link is null && !mapping.Covers(item.Status))
                continue; // not far enough along to exist in the tracker
            if (link is null && item.DeliveredIn is not null)
                continue; // built outside the toolkit: its tracker item, if it has one, exists there already
            if (link?.LastSyncedAt >= message.CreatedAt)
                continue; // a push after this event already carried its change

            var data = new ExternalItem(
                item.Title,
                string.IsNullOrWhiteSpace(item.Description) ? null : item.Description,
                item.Priority,
                mapping.States is { } states && states.TryGetValue(item.Status, out var state) ? state : null);
            var now = readAt;

            try
            {
                var target = new TrackerConnection(connection.BaseUrl, connection.AuthType,
                    connection.EncryptedCredentials.Length == 0 ? null : protector.Unprotect(connection.EncryptedCredentials));
                if (link is null)
                {
                    var created = await tracker.CreateAsync(target, mapping, data, ct);
                    link = new ExternalSyncMap(item.Id, connection.Id, created.Id, created.Url);
                    link.RecordSuccess(now);
                    db.ExternalSyncMap.Add(link);
                }
                else
                {
                    await tracker.UpdateAsync(target, mapping, link.ExternalId, data, ct);
                    link.RecordSuccess(now);
                }
            }
            catch (ExternalItemMissingException)
            {
                link!.MarkMissing(now); // not a retryable failure: a person decides
            }
            catch (Exception e) when (e is ExternalSyncException or CredentialException)
            {
                link?.RecordFailure(e.Message, now);
                failures.Add($"{connection.Name}: {e.Message}");
            }
        }

        if (failures.Count > 0)
            throw new ExternalSyncException(string.Join(" ", failures)); // the outbox retries; failures on links are kept
    }

    private static Guid? ReadWorkItemId(string payload)
    {
        try
        {
            using var json = JsonDocument.Parse(payload);
            return json.RootElement.TryGetProperty("workItemId", out var id) && id.ValueKind == JsonValueKind.String
                && id.TryGetGuid(out var guid) ? guid : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
