using Fdd.Core.Abstractions;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.Analysis;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.WorkItems.Queries.GetWorkItem;

internal sealed class GetWorkItemHandler(FddDbContext db, ICurrentUser user, TimeProvider clock)
    : IQueryHandler<GetWorkItemQuery, Result<WorkItemSummary>>
{
    public async Task<Result<WorkItemSummary>> Handle(GetWorkItemQuery query, CancellationToken ct)
    {
        var row = await db.WorkItems.AsNoTracking()
            .Where(w => w.Id == query.WorkItemId && w.ProjectId == user.ProjectId)
            .Select(w => new
            {
                w.Id, w.Type, w.Title, w.Status, w.AuthorId, w.RelatedFeatureId, w.Priority, w.Severity,
                w.TouchesCoreSystem, w.IsStale, w.FeatureFilePath, w.ClaimedById, w.ClaimExpiresAt, w.ApprovalRound, w.DeliveredIn,
            })
            .SingleOrDefaultAsync(ct);

        if (row is null)
            return Error.NotFound($"No work item {query.WorkItemId} in this project.");

        var previousRound = row.ApprovalRound - 1;
        var decisions = await db.WorkItemApprovals.AsNoTracking()
            .Where(a => a.WorkItemId == row.Id && a.Stage == ApprovalStage.Feature
                && (a.Round == row.ApprovalRound || a.Round == previousRound))
            .Select(a => new { a.Round, a.Decision, a.Reason, a.DecidedById })
            .ToListAsync(ct);

        var deciders = decisions.Where(d => d.Decision == ApprovalDecision.Rejected && d.DecidedById != null).Select(d => d.DecidedById!.Value).ToList();
        var names = deciders.Count == 0 ? [] : await db.People.AsNoTracking()
            .Where(p => deciders.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => p.Name, ct);

        var versions = await db.WorkItemDocuments.AsNoTracking()
            .Where(d => d.WorkItemId == row.Id)
            .Select(d => new { d.Version, d.IsApprovedVersion })
            .ToListAsync(ct);

        var current = decisions.Where(d => d.Round == row.ApprovalRound).ToList();
        List<Rejection> RejectionsIn(int round) => decisions
            .Where(d => d.Round == round && d.Decision == ApprovalDecision.Rejected)
            .Select(d => new Rejection(d.DecidedById is { } by && names.TryGetValue(by, out var name) ? name : "unknown", d.Reason ?? ""))
            .ToList();

        var analyzeNow = row is { Type: WorkItemType.Feature, Status: WorkItemStatus.Accepted }
            && (await AutomaticAnalysis.FindAsync(db, user, clock.GetUtcNow().UtcDateTime, ct, only: row.Id)).Count > 0;

        return new WorkItemSummary(
            row.Id, WorkItem.RefFor(row.Id), row.Type, row.Title, row.Status, row.AuthorId, row.RelatedFeatureId, row.Priority, row.Severity,
            row.TouchesCoreSystem, row.IsStale, row.FeatureFilePath, row.ClaimedById, row.ClaimExpiresAt, row.ApprovalRound,
            ApprovalsApproved: current.Count(d => d.Decision == ApprovalDecision.Approved),
            ApprovalsRejected: current.Count(d => d.Decision == ApprovalDecision.Rejected),
            ApprovalsPending: current.Count(d => d.Decision == ApprovalDecision.Pending),
            AllowedNextStatuses: WorkItemTransitions.AllowedFrom(row.Type, row.Status),
            Rejections: RejectionsIn(row.ApprovalRound),
            LatestVersion: versions.Count == 0 ? null : versions.Max(v => v.Version),
            ApprovedVersion: versions.Where(v => v.IsApprovedVersion).Select(v => (int?)v.Version).Max(),
            PreviousRoundRejections: RejectionsIn(row.ApprovalRound - 1),
            DeliveredIn: row.DeliveredIn,
            AnalyzeNow: analyzeNow ? true : null);
    }
}
