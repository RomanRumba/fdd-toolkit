using Fdd.Core.Abstractions;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.WorkItems;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Bugs.Queries.FindSimilarBugs;

internal sealed class FindSimilarBugsHandler(FddDbContext db, ICurrentUser user) : IQueryHandler<FindSimilarBugsQuery, IReadOnlyList<SimilarBug>>
{
    public async Task<IReadOnlyList<SimilarBug>> Handle(FindSimilarBugsQuery query, CancellationToken ct)
    {
        var words = TextSimilarity.Words(query.Description);
        if (words.Count == 0)
            return [];

        var bugs = await db.WorkItems.AsNoTracking()
            .Where(w => w.ProjectId == user.ProjectId && w.Type == WorkItemType.Bug && w.Status != WorkItemStatus.Cancelled)
            .Select(w => new { w.Id, w.Title, w.Description, w.Status, w.Severity })
            .ToListAsync(ct);

        return bugs
            .Select(b => new SimilarBug(b.Id, b.Title, TextSimilarity.Preview(b.Description), b.Status, b.Severity,
                TextSimilarity.Score(words, TextSimilarity.Words(b.Title + " " + b.Description))))
            .Where(b => b.Score > 0)
            .OrderByDescending(b => b.Score)
            .Take(Math.Clamp(query.Limit, 1, 20))
            .ToList();
    }
}
