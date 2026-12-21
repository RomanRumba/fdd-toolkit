using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.WorkItems.Queries.ListSessionStart;
using Fdd.Core.Persistence;
using Fdd.Core.Settings;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.People.Queries.GetAgentActivity;

internal sealed class GetAgentActivityHandler(FddDbContext db, ICurrentUser user, TimeProvider clock)
    : IQueryHandler<GetAgentActivityQuery, AgentActivity>
{
    private const int MaxRecent = 10;
    private const int MaxPerList = 20;

    public async Task<AgentActivity> Handle(GetAgentActivityQuery query, CancellationToken ct)
    {
        var project = user.ProjectId;
        var now = clock.GetUtcNow().UtcDateTime;
        var days = Math.Clamp(query.Days, 1, 90);
        var since = now.AddDays(-days);

        var agents = await (
                from pr in db.PersonRoles.AsNoTracking()
                join p in db.People.AsNoTracking() on pr.PersonId equals p.Id
                join r in db.Roles.AsNoTracking() on pr.RoleId equals r.Id
                where pr.ProjectId == project && p.Kind == PersonKind.Agent
                select new { p.Id, p.Name, Role = r.Name })
            .ToListAsync(ct);
        if (agents.Count == 0)
            return new AgentActivity(days, [], [], []);
        var agentIds = agents.Select(a => a.Id).Distinct().ToList();

        var settings = await db.LoadSettingsAsync(project, ct);
        var items = db.WorkItems.AsNoTracking().Where(w => w.ProjectId == project);

        var claimed = await items
            .Where(w => w.ClaimedById != null && agentIds.Contains(w.ClaimedById.Value) && w.ClaimExpiresAt > now)
            .Include(w => w.Approvals) // the job depends on them
            .OrderBy(w => w.ClaimedAt)
            .ToListAsync(ct);

        var steps = await (
                from h in db.WorkItemStatusHistory.AsNoTracking()
                join w in items on h.WorkItemId equals w.Id
                where agentIds.Contains(h.ChangedById) && h.CreatedAt >= since
                orderby h.CreatedAt descending
                select new { h.ChangedById, h.WorkItemId, w.Title, h.From, h.To, h.CreatedAt })
            .Take(agentIds.Count * MaxRecent * 2)
            .ToListAsync(ct);

        // Features agents built that are done, or that agents failed too often: both wait for a human.
        var built = await items
            .Where(w => w.Type == WorkItemType.Feature
                && (w.Status == WorkItemStatus.InBuild || w.Status == WorkItemStatus.InReview)
                && ((w.SubmittedForReviewById != null && agentIds.Contains(w.SubmittedForReviewById.Value))
                    || (w.SubmittedForReviewById == null && w.BuildStartedById != null && agentIds.Contains(w.BuildStartedById.Value))))
            .AsSplitQuery()
            .Include(w => w.Approvals)
            .Include(w => w.Tasks)
            .OrderBy(w => w.Priority == null).ThenBy(w => w.Priority).ThenBy(w => w.CreatedAt)
            .ToListAsync(ct);
        var toConfirm = built.Where(w => w.IsReadyToConfirm(settings))
            .Select(w => new WaitingItem(w.Id, w.Title, settings.AgentsMay(SettingKeys.AgentsCompleteFeature)
                ? "built by an agent: an agent may complete it, or you can check it and confirm completion"
                : "built by an agent: check it, then confirm completion"))
            .Take(MaxPerList).ToList();
        var escalated = built.Where(w => !w.IsReadyToConfirm(settings) && w.IsEscalatedFromAgents(settings))
            .Select(w => new WaitingItem(w.Id, w.Title, $"agents failed its code review {w.RejectedCodeReviews} times: a human builds it now"))
            .Take(MaxPerList).ToList();

        var agentSet = agentIds.ToHashSet();
        var reports = agents
            .GroupBy(a => (a.Id, a.Name))
            .OrderBy(g => g.Key.Name)
            .Select(g => new AgentReport(
                g.Key.Id,
                g.Key.Name,
                g.Select(a => a.Role).Order().ToList(),
                claimed.Where(w => w.ClaimedById == g.Key.Id)
                    .Select(w => new AgentClaim(w.Id, w.Ref, w.Title, w.AgentJob(settings, agentSet), w.Status.ToString(), w.ClaimExpiresAt!.Value))
                    .ToList(),
                steps.Where(s => s.ChangedById == g.Key.Id)
                    .Take(MaxRecent)
                    .Select(s => new AgentStep(s.WorkItemId, WorkItem.RefFor(s.WorkItemId), s.Title, s.From?.ToString(), s.To.ToString(), s.CreatedAt))
                    .ToList()))
            .ToList();

        return new AgentActivity(days, reports, toConfirm, escalated);
    }
}
