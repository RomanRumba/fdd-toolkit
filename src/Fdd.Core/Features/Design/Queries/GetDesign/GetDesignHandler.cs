using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Schema;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.Analysis.Queries.GetAnalysis;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Design.Queries.GetDesign;

internal sealed class GetDesignHandler(FddDbContext db, ICurrentUser user) : IQueryHandler<GetDesignQuery, Result<DesignView>>
{
    public async Task<Result<DesignView>> Handle(GetDesignQuery query, CancellationToken ct)
    {
        var item = await db.WorkItems.AsNoTracking()
            .AsSplitQuery() // one query per collection: rows do not multiply
            .Include(w => w.Approvals)
            .Include(w => w.Tasks)
            .SingleOrDefaultAsync(w => w.Id == query.WorkItemId && w.ProjectId == user.ProjectId, ct);
        if (item is null)
            return Error.NotFound($"No work item {query.WorkItemId} in this project.");

        var settings = await db.LoadSettingsAsync(user.ProjectId, ct);
        var review = item.DesignedAt is null ? null : item.Approvals
            .Where(a => a.Stage == ApprovalStage.DesignReview && a.CreatedAt >= item.DesignedAt)
            .OrderByDescending(a => a.CreatedAt)
            .FirstOrDefault();
        var reviewer = review?.DecidedById is { } id
            ? await db.People.Where(p => p.Id == id).Select(p => p.Name).SingleOrDefaultAsync(ct)
            : null;

        var changes = await SchemaChangeReader.Read(db,
            db.SchemaChanges.Where(s => s.WorkItemId == item.Id && s.Status != SchemaChangeStatus.Discarded), ct);

        return new DesignView(
            item.Id,
            item.Status,
            item.DesignState(settings),
            item.DesignApproach,
            item.DesignedById,
            item.DesignedAt,
            item.DesignReviewRequired(settings),
            review is null ? null : new DesignReviewView(review.Decision == ApprovalDecision.Rejected ? "ChangesRequested" : review.Decision.ToString(), reviewer, review.Reason, review.DecidedAt),
            item.Tasks.OrderBy(t => t.Order).Select(t => new TaskView(t.Id, t.Order, t.Title, t.Status, t.CompletedAt)).ToList(),
            changes,
            item.FeatureFilePath,
            item.AsBuilt);
    }
}
