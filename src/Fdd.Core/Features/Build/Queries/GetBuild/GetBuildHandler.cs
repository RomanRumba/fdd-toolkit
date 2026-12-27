using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Schema;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.Analysis.Queries.GetAnalysis;
using Fdd.Core.Features.Design.Queries.GetDesign;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Build.Queries.GetBuild;

internal sealed class GetBuildHandler(FddDbContext db, ICurrentUser user) : IQueryHandler<GetBuildQuery, Result<BuildView>>
{
    public async Task<Result<BuildView>> Handle(GetBuildQuery query, CancellationToken ct)
    {
        var item = await db.WorkItems.AsNoTracking()
            .AsSplitQuery() // one query per collection: rows do not multiply
            .Include(w => w.Approvals)
            .Include(w => w.Tasks)
            .SingleOrDefaultAsync(w => w.Id == query.WorkItemId && w.ProjectId == user.ProjectId, ct);
        if (item is null)
            return Error.NotFound($"No work item {query.WorkItemId} in this project.");

        var settings = await db.LoadSettingsAsync(user.ProjectId, ct);
        var builderId = item.SubmittedForReviewById ?? item.BuildStartedById;
        var builder = builderId is { } id ? await db.People.Where(p => p.Id == id).Select(p => p.Name).SingleOrDefaultAsync(ct) : null;

        var tasks = item.Tasks.OrderBy(t => t.Order).Select(t => new TaskView(t.Id, t.Order, t.Title, t.Status, t.CompletedAt)).ToList();
        var done = tasks.Count(t => t.Status is WorkItemTaskStatus.Done or WorkItemTaskStatus.Skipped);
        var review = item.CodeReviewState(settings);
        var canComplete = review == CodeReviewState.NotRequired
            ? item.Status is WorkItemStatus.InBuild or WorkItemStatus.InReview && done == tasks.Count
            : item.Status == WorkItemStatus.InReview && review == CodeReviewState.Passed;

        var changes = await SchemaChangeReader.Read(db,
            db.SchemaChanges.Where(s => s.WorkItemId == item.Id && s.Status != SchemaChangeStatus.Discarded), ct);

        var reviewByFreshAgent = review == CodeReviewState.Pending && item.SubmittedForReviewById is { } submitter
            && await db.IsOnlyDeveloperAsync(submitter, user.ProjectId, ct);

        return new BuildView(item.Id, item.Ref, item.Status, done, tasks.Count, tasks, review, builder,
            item.ReviewSummary, canComplete, item.FeatureFilePath, changes, reviewByFreshAgent, item.AsBuilt,
            item.Status is WorkItemStatus.InReview ? await Documents.ApprovalChanges.SinceApproval(db, item.Id, ct) : null);
    }
}
