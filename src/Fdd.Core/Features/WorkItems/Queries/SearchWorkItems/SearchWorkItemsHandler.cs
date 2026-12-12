using Fdd.Core.Abstractions;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.WorkItems.Queries.SearchWorkItems;

internal sealed class SearchWorkItemsHandler(FddDbContext db, ICurrentUser user) : IQueryHandler<SearchWorkItemsQuery, IReadOnlyList<WorkItemMatch>>
{
    public async Task<IReadOnlyList<WorkItemMatch>> Handle(SearchWorkItemsQuery query, CancellationToken ct)
    {
        var items = db.WorkItems.AsNoTracking().Where(w => w.ProjectId == user.ProjectId);
        if (query.Type is { } type)
            items = items.Where(w => w.Type == type);
        if (query.Statuses is { Count: > 0 } statuses)
        {
            var wanted = statuses.ToList();
            items = items.Where(w => wanted.Contains(w.Status));
        }
        if (query.RelatedToId is { } related)
            items = items.Where(w => w.RelatedFeatureId == related);

        var rows = await items
            .Select(w => new { w.Id, w.Type, w.Title, w.Description, w.Status, w.Severity, w.Priority, w.RelatedFeatureId, w.CreatedAt, w.CompletedAt })
            .ToListAsync(ct);
        var limit = Math.Clamp(query.Limit, 1, 50);
        var text = query.Text?.Trim() ?? "";

        // A ref names one item exactly.
        if (text.StartsWith("FDD-", StringComparison.OrdinalIgnoreCase))
            return rows.Where(r => string.Equals(WorkItem.RefFor(r.Id), text, StringComparison.OrdinalIgnoreCase))
                .Select(r => Match(r.Id, r.Type, r.Title, r.Status, r.Severity, r.Priority, r.RelatedFeatureId, r.CreatedAt, r.CompletedAt, 1))
                .ToList();

        var words = TextSimilarity.Words(text);
        if (words.Count == 0)
            return rows.OrderByDescending(r => r.CreatedAt).Take(limit)
                .Select(r => Match(r.Id, r.Type, r.Title, r.Status, r.Severity, r.Priority, r.RelatedFeatureId, r.CreatedAt, r.CompletedAt, 0))
                .ToList();

        return rows
            .Select(r => Match(r.Id, r.Type, r.Title, r.Status, r.Severity, r.Priority, r.RelatedFeatureId, r.CreatedAt, r.CompletedAt,
                TextSimilarity.Score(words, TextSimilarity.Words(r.Title + " " + r.Description))))
            .Where(m => m.Score > 0)
            .OrderByDescending(m => m.Score).ThenByDescending(m => m.CreatedAt)
            .Take(limit)
            .ToList();
    }

    private static WorkItemMatch Match(Guid id, WorkItemType type, string title, WorkItemStatus status, Severity? severity,
        int? priority, Guid? related, DateTime created, DateTime? completed, double score) =>
        new(id, WorkItem.RefFor(id), type, title, status, severity, priority, related, created, completed, score);
}
