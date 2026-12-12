using System.Globalization;
using System.Text.Json;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Integrations;
using Fdd.Core.Persistence;
using Fdd.Core.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Fdd.Core.Outbox.Handlers;

/// <summary>
/// Sends the project's notifications through its one active channel, without an AI session. Recipients are fixed per
/// event; the project words the messages and chooses which events send anything. Best effort: a message is sent once,
/// on the first attempt, so retries of other work never send it twice; a failed send is written to the server's log
/// (never its text). Nobody is told about their own action, and people without an address are left to the session
/// start check. Sent notifications are not stored.
/// </summary>
internal sealed class NotificationHandler(
    FddDbContext db,
    IEnumerable<INotificationChannel> channels,
    CredentialProtector protector,
    ILogger<NotificationHandler> log) : IOutboxHandler
{
    private static readonly HashSet<string> Types =
    [
        "FeatureSubmitted", "ApprovalDecisionRecorded", "StatusChanged", "CoreFeatureFlagged", "DesignReviewRequested",
        "DesignReviewed", "CodeReviewRequested", "CodeReviewed", "BugQuestionAsked", "BugQuestionAnswered",
    ];

    public bool Handles(string messageType) => Types.Contains(messageType);

    public async Task HandleAsync(OutboxMessage message, CancellationToken ct)
    {
        if (message.Attempts > 0 || message.ProjectId is not { } projectId)
            return; // already tried once: notifications are not repeated

        var connection = await db.ExternalConnections.AsNoTracking()
            .SingleOrDefaultAsync(c => c.ProjectId == projectId && c.NotificationRules != null, ct);
        if (connection is null || channels.FirstOrDefault(c => c.ServiceType == connection.ServiceType) is not { } channel)
            return;
        var (rules, _) = NotificationRules.Parse(connection.NotificationRules!);
        if (rules is null)
            return;

        using var payload = JsonDocument.Parse(message.Payload);
        var data = payload.RootElement;
        if (Id(data, "workItemId") is not { } workItemId)
            return;
        var item = await db.WorkItems.AsNoTracking().SingleOrDefaultAsync(w => w.Id == workItemId && w.ProjectId == projectId, ct);
        if (item is null)
            return;

        var (eventName, actor) = Classify(message.Type, data);
        if (eventName is null || !rules.Messages.TryGetValue(eventName, out var template))
            return;
        if (eventName == NotificationEvents.FeatureSubmitted)
            actor = item.AuthorId; // only the author submits

        var recipients = (await Recipients(eventName, item, data, projectId, ct)).Where(id => id != actor).Distinct().ToList();
        if (recipients.Count == 0)
            return;

        var names = await db.People.AsNoTracking()
            .Where(p => recipients.Contains(p.Id) || p.Id == item.AuthorId || p.Id == actor)
            .ToDictionaryAsync(p => p.Id, p => new { p.Name }, ct);
        // Addresses are per project: the same person can be a different member in another project's Slack.
        var addresses = await db.MemberSettings.AsNoTracking()
            .Where(m => m.ProjectId == projectId && recipients.Contains(m.PersonId) && m.NotificationAddress != null)
            .ToDictionaryAsync(m => m.PersonId, m => m.NotificationAddress!, ct);
        var text = NotificationRules.Render(template, new Dictionary<string, string?>
        {
            ["title"] = item.Title,
            ["id"] = item.Id.ToString(),
            ["author"] = names.GetValueOrDefault(item.AuthorId)?.Name,
            ["by"] = actor is { } a ? names.GetValueOrDefault(a)?.Name : null,
            ["decision"] = Text(data, "decision")?.ToLowerInvariant(),
            ["reason"] = Text(data, "reason"),
            ["status"] = item.Status.ToString(),
            ["likelihood"] = data.TryGetProperty("likelihood", out var l) && l.ValueKind == JsonValueKind.Number
                ? l.GetDouble().ToString("0.##", CultureInfo.InvariantCulture) : null,
            ["reasons"] = Text(data, "reasons"),
            ["severity"] = item.Severity?.ToString().ToLowerInvariant(),
            ["question"] = Text(data, "question"),
            ["answer"] = Text(data, "answer"),
        });

        TrackerConnection target;
        try
        {
            target = new TrackerConnection(connection.BaseUrl, connection.AuthType,
                connection.EncryptedCredentials.Length == 0 ? null : protector.Unprotect(connection.EncryptedCredentials));
        }
        catch (CredentialException e)
        {
            log.LogWarning("Notifications through {Connection} cannot be sent: {Problem}", connection.Name, e.Message);
            return;
        }

        foreach (var recipient in recipients)
        {
            if (addresses.GetValueOrDefault(recipient) is not { Length: > 0 } address)
                continue;
            try
            {
                await channel.SendAsync(target, address, text, ct);
            }
            catch (ExternalSyncException e)
            {
                log.LogWarning("A {Event} notification through {Connection} was not delivered: {Problem}", eventName, connection.Name, e.Message);
            }
        }
    }

    /// <summary>The event to notify about, and who caused it (never notified about their own action).</summary>
    private static (string? Event, Guid? Actor) Classify(string type, JsonElement data) => type switch
    {
        "FeatureSubmitted" => (NotificationEvents.FeatureSubmitted, null),
        "ApprovalDecisionRecorded" => (NotificationEvents.DecisionRecorded, Id(data, "decidedById")),
        "CoreFeatureFlagged" => (NotificationEvents.CoreFeatureFlagged, Id(data, "flaggedById")),
        "DesignReviewRequested" => (NotificationEvents.DesignReviewRequested, Id(data, "designedById")),
        "DesignReviewed" => (NotificationEvents.DesignReviewed, Id(data, "reviewedById")),
        "CodeReviewRequested" => (NotificationEvents.CodeReviewRequested, Id(data, "submittedById")),
        "CodeReviewed" => (NotificationEvents.CodeReviewed, Id(data, "reviewedById")),
        "BugQuestionAsked" => (NotificationEvents.BugQuestionAsked, Id(data, "askedById")),
        "BugQuestionAnswered" => (NotificationEvents.BugQuestionAnswered, Id(data, "answeredById")),
        "StatusChanged" => (Text(data, "to") switch
        {
            nameof(WorkItemStatus.Accepted) => NotificationEvents.FeatureAccepted,
            nameof(WorkItemStatus.Rejected) => NotificationEvents.FeatureRejected,
            nameof(WorkItemStatus.NeedsClarification) => NotificationEvents.ClarificationRequested,
            nameof(WorkItemStatus.Analyzed) => NotificationEvents.FeatureAnalyzed,
            nameof(WorkItemStatus.Completed) => NotificationEvents.FeatureCompleted,
            nameof(WorkItemStatus.Reported) => NotificationEvents.BugReported,
            nameof(WorkItemStatus.Testing) => NotificationEvents.BugReadyToTest,
            _ => null,
        }, Id(data, "changedById")),
        _ => (null, null),
    };

    private async Task<IEnumerable<Guid>> Recipients(string eventName, WorkItem item, JsonElement data, Guid projectId, CancellationToken ct)
    {
        switch (eventName)
        {
            case NotificationEvents.FeatureSubmitted:
                var people = new List<Guid>();
                var roles = new List<Guid>();
                if (data.TryGetProperty("approvers", out var approvers))
                {
                    foreach (var approver in approvers.EnumerateArray())
                    {
                        if (Id(approver, "personId") is { } person)
                            people.Add(person);
                        if (Id(approver, "roleId") is { } role)
                            roles.Add(role);
                    }
                }
                var roleHolders = await db.PersonRoles.AsNoTracking()
                    .Where(pr => pr.ProjectId == projectId && roles.Contains(pr.RoleId))
                    .Select(pr => pr.PersonId)
                    .ToListAsync(ct);
                return people.Concat(roleHolders);

            case NotificationEvents.FeatureAccepted:
                var developerRoles = BuiltInRoles.All.Where(r => r.Name is BuiltInRoles.Developer or BuiltInRoles.SeniorDeveloper).Select(r => r.Id).ToList();
                var developers = await db.PersonRoles.AsNoTracking()
                    .Where(pr => pr.ProjectId == projectId && developerRoles.Contains(pr.RoleId))
                    .Select(pr => pr.PersonId)
                    .ToListAsync(ct);
                return developers.Prepend(item.AuthorId);

            case NotificationEvents.DesignReviewRequested:
                var seniorRole = BuiltInRoles.All.Single(r => r.Name == BuiltInRoles.SeniorDeveloper).Id;
                return await db.PersonRoles.AsNoTracking()
                    .Where(pr => pr.ProjectId == projectId && pr.RoleId == seniorRole)
                    .Select(pr => pr.PersonId)
                    .ToListAsync(ct);

            case NotificationEvents.DesignReviewed:
                return Id(data, "designedById") is { } designer ? [designer] : [];

            case NotificationEvents.BugReported:
            case NotificationEvents.CodeReviewRequested:
                var developerRoleIds = BuiltInRoles.All.Where(r => r.Name is BuiltInRoles.Developer or BuiltInRoles.SeniorDeveloper).Select(r => r.Id).ToList();
                return await db.PersonRoles.AsNoTracking()
                    .Where(pr => pr.ProjectId == projectId && developerRoleIds.Contains(pr.RoleId))
                    .Select(pr => pr.PersonId)
                    .ToListAsync(ct);

            case NotificationEvents.CodeReviewed:
                return Id(data, "builtById") is { } builder ? [builder] : [];

            case NotificationEvents.BugQuestionAnswered:
                return Id(data, "askedById") is { } asker ? [asker] : [];

            case NotificationEvents.CoreFeatureFlagged:
                return await (
                        from m in db.MemberSettings.AsNoTracking()
                        where m.ProjectId == projectId && m.NotifyOnCoreFeatures
                            && db.PersonRoles.Any(pr => pr.PersonId == m.PersonId && pr.ProjectId == projectId)
                        select m.PersonId)
                    .ToListAsync(ct);

            default:
                return [item.AuthorId];
        }
    }

    private static Guid? Id(JsonElement data, string property) =>
        data.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String && value.TryGetGuid(out var id) ? id : null;

    private static string? Text(JsonElement data, string property) =>
        data.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
