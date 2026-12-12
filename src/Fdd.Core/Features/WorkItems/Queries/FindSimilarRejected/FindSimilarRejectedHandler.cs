using Fdd.Core.Abstractions;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.WorkItems.Queries.FindSimilarRejected;

internal sealed class FindSimilarRejectedHandler(FddDbContext db, ICurrentUser user)
    : IQueryHandler<FindSimilarRejectedQuery, IReadOnlyList<RejectedMatch>>
{
    public async Task<IReadOnlyList<RejectedMatch>> Handle(FindSimilarRejectedQuery query, CancellationToken ct)
    {
        var idea = TextSimilarity.Words(query.Idea);
        if (idea.Count == 0)
            return [];

        var rejected = await db.WorkItems.AsNoTracking()
            .Where(w => w.ProjectId == user.ProjectId && w.Type == WorkItemType.Feature && w.Status == WorkItemStatus.Rejected)
            .Select(w => new { w.Id, w.Title, w.Description, w.RejectionReason })
            .ToListAsync(ct);

        return rejected
            .Select(r => new RejectedMatch(r.Id, r.Title, TextSimilarity.Preview(r.Description), r.RejectionReason,
                TextSimilarity.Score(idea, TextSimilarity.Words(r.Title + " " + r.Description))))
            .Where(m => m.Score > 0)
            .OrderByDescending(m => m.Score)
            .Take(Math.Clamp(query.Limit, 1, 20))
            .ToList();
    }
}
