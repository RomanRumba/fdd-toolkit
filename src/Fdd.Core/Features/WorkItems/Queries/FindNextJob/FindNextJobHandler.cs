using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.Visions;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.HandOff;
using Fdd.Core.Features.HandOff.Queries.GetHandOff;
using Fdd.Core.Persistence;
using Fdd.Core.Security;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.WorkItems.Queries.FindNextJob;

internal sealed class FindNextJobHandler(FddDbContext db, ICurrentUser user, TimeProvider clock, AgentGuard guard)
    : IQueryHandler<FindNextJobQuery, NextJobs>
{
    private const int MaxJobs = 10;

    private static readonly WorkItemStatus[] OpenStatuses =
    [
        WorkItemStatus.Reported, WorkItemStatus.Assessing, WorkItemStatus.Partial, WorkItemStatus.Failed, WorkItemStatus.Fixing,
        WorkItemStatus.WaitingForApproval, WorkItemStatus.Accepted, WorkItemStatus.Analyzed, WorkItemStatus.InDesign, WorkItemStatus.InBuild, WorkItemStatus.InReview,
    ];

    // Finish work before starting new work: what unblocks others comes first.
    // Panel jobs are ordered as "panel".
    private const string PanelJob = "panel";

    private static readonly string[] JobOrder =
    [
        WorkItem.CompleteJob, PanelJob, WorkItem.ReviewJob, WorkItem.ReviseJob, WorkItem.FixJob, WorkItem.BuildJob, WorkItem.AssessJob,
        WorkItem.DesignJob, WorkItem.AnalyzeJob,
    ];

    public async Task<NextJobs> Handle(FindNextJobQuery query, CancellationToken ct)
    {
        var me = user.PersonId;
        var now = clock.GetUtcNow().UtcDateTime;
        var settings = await db.LoadSettingsAsync(user.ProjectId, ct);
        var allowed = await guard.AllowedStepsAsync(settings, ct);
        var isAgent = await guard.IsAgentAsync(ct);

        var visionId = await db.Visions.Where(v => v.ProjectId == user.ProjectId && v.Status == VisionStatus.Approved)
            .Select(v => (Guid?)v.Id).FirstOrDefaultAsync(ct);
        if (query.Vision && visionId is null)
            return new NextJobs([]);

        var open = db.WorkItems.AsNoTracking()
            .Where(w => w.ProjectId == user.ProjectId && OpenStatuses.Contains(w.Status)
                && (query.Vision ? w.VisionId == visionId : !isAgent || w.VisionId == null))
            .Include(w => w.Approvals);
        var items = query.HandOff
            ? await open.Include(w => w.Dependencies).AsSplitQuery()
                .Where(w => w.Type == WorkItemType.Feature && (query.Feature == null || w.Id == query.Feature)).ToListAsync(ct)
            : await open.ToListAsync(ct);

        var agentIds = isAgent ? await guard.AgentIdsAsync(ct) : new HashSet<Guid>();
        if (query.HandOff)
        {
            if (!isAgent)
                return new NextJobs([]); // a human hands work off, and never takes it here
            var rules = await HandOffRules.LoadAsync(db, items, settings, agentIds, me, now, ct);
            items.RemoveAll(w => rules.Check(w).State != HandOffState.Ready);
        }
        bool? onlyDeveloper = null;
        var jobs = new List<(WorkItem Item, string Job)>();
        foreach (var item in items)
        {
            // An agent gets panel jobs at review gates, never one agent's review; a human decides gates outside the queue.
            if ((isAgent ? item.AgentJob(settings, agentIds) : item.QueuedJob(settings)) is not { } job
                || (item.IsClaimedAt(now) && item.ClaimedById != me)
                || !allowed(AgentGuard.StepFor(item, job, settings, agentIds))
                || (job == WorkItem.BuildJob && isAgent && item.IsEscalatedFromAgents(settings)))
                continue;
            // A build stays with its human until they give it away, also after a review sent it back. A hand-off checked this.
            if (job == WorkItem.BuildJob && isAgent && !query.HandOff && item.IsHumansBuild(agentIds))
                continue;
            // A human completes from session_start, not from the queue, and a human's own build stays theirs to complete.
            if (job == WorkItem.CompleteJob && !query.HandOff && !(isAgent && item.SubmittedForReviewById is { } builder && agentIds.Contains(builder)))
                continue;
            // Nobody reviews their own code, unless they are the only developer (then a fresh agent does it).
            if (job == WorkItem.ReviewJob && item.SubmittedForReviewById == me
                && !(onlyDeveloper ??= await db.IsOnlyDeveloperAsync(me, user.ProjectId, ct)))
                continue;
            jobs.Add((item, job));
        }

        return new NextJobs(jobs
            .OrderBy(j => j.Item.IsClaimedAt(now) && j.Item.ClaimedById == me ? 0 : 1)
            .ThenBy(j => isAgent ? j.Item.GivenToAgentsAt ?? DateTime.MaxValue : DateTime.MaxValue) // what a human gave to agents is next
            .ThenBy(j => Array.IndexOf(JobOrder, WorkItem.IsPanelJob(j.Job) ? PanelJob : j.Job))
            .ThenBy(j => j.Item.Severity == Severity.Critical ? 0 : 1)
            .ThenBy(j => j.Item.Priority ?? int.MaxValue)
            .ThenBy(j => j.Item.CreatedAt)
            .Take(query.HandOff ? int.MaxValue : MaxJobs) // a hand-off passes over the ones it left for a human
            .Select(j => new NextJob(j.Item.Id, j.Item.Title, j.Job, SkillFor(j.Job)))
            .ToList());
    }

    private static string SkillFor(string job) => job switch
    {
        WorkItem.AssessJob or WorkItem.FixJob => "fix-bug",
        WorkItem.AnalyzeJob => "analyze",
        WorkItem.CompleteJob => "build", // its last section
        WorkItem.ReviseJob => "update-feature",
        _ when WorkItem.IsPanelJob(job) => "panel-review",
        _ => job, // design, build, review
    };
}
