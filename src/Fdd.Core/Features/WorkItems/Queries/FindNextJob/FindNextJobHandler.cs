using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.Visions;
using Fdd.Core.Domain.WorkItems;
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
        WorkItemStatus.Accepted, WorkItemStatus.Analyzed, WorkItemStatus.InDesign, WorkItemStatus.InBuild, WorkItemStatus.InReview,
    ];

    // Finish work before starting new work: what unblocks others comes first.
    private static readonly string[] JobOrder =
        [WorkItem.CompleteJob, WorkItem.ReviewJob, WorkItem.FixJob, WorkItem.BuildJob, WorkItem.AssessJob, WorkItem.DesignJob, WorkItem.AnalyzeJob];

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

        var items = await db.WorkItems.AsNoTracking()
            .Where(w => w.ProjectId == user.ProjectId && OpenStatuses.Contains(w.Status)
                && (query.Vision ? w.VisionId == visionId : !isAgent || w.VisionId == null))
            .Include(w => w.Approvals)
            .ToListAsync(ct);

        var agentIds = isAgent
            ? (await db.People.AsNoTracking().Where(p => p.Kind == PersonKind.Agent).Select(p => p.Id).ToListAsync(ct)).ToHashSet()
            : [];
        bool? onlyDeveloper = null;
        var jobs = new List<(WorkItem Item, string Job)>();
        foreach (var item in items)
        {
            if (item.QueuedJob(settings) is not { } job
                || (item.IsClaimedAt(now) && item.ClaimedById != me)
                || !allowed(AgentGuard.StepForJob(job))
                || (job == WorkItem.BuildJob && isAgent && item.IsEscalatedFromAgents(settings)))
                continue;
            // A human completes from session_start, not from the queue, and a human's own build stays theirs to complete.
            if (job == WorkItem.CompleteJob && !(isAgent && item.SubmittedForReviewById is { } builder && agentIds.Contains(builder)))
                continue;
            // Nobody reviews their own code, unless they are the only developer (then a fresh agent does it).
            if (job == WorkItem.ReviewJob && item.SubmittedForReviewById == me
                && !(onlyDeveloper ??= await db.IsOnlyDeveloperAsync(me, user.ProjectId, ct)))
                continue;
            jobs.Add((item, job));
        }

        return new NextJobs(jobs
            .OrderBy(j => j.Item.IsClaimedAt(now) && j.Item.ClaimedById == me ? 0 : 1)
            .ThenBy(j => Array.IndexOf(JobOrder, j.Job))
            .ThenBy(j => j.Item.Severity == Severity.Critical ? 0 : 1)
            .ThenBy(j => j.Item.Priority ?? int.MaxValue)
            .ThenBy(j => j.Item.CreatedAt)
            .Take(MaxJobs)
            .Select(j => new NextJob(j.Item.Id, j.Item.Title, j.Job, SkillFor(j.Job)))
            .ToList());
    }

    private static string SkillFor(string job) => job switch
    {
        WorkItem.AssessJob or WorkItem.FixJob => "fix-bug",
        WorkItem.AnalyzeJob => "analyze",
        WorkItem.CompleteJob => "build", // its last section
        _ => job, // design, build, review
    };
}
