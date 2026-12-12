using Fdd.Core.Abstractions;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.WorkItems.Queries.ListSessionStart;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Planning.Queries.ListTodo;

internal sealed class ListTodoHandler(FddDbContext db, ICurrentUser user) : IQueryHandler<ListTodoQuery, PlanList>
{
    public async Task<PlanList> Handle(ListTodoQuery query, CancellationToken ct)
    {

        var analyzed = await db.WorkItems.AsNoTracking()
            .AsSplitQuery() // one query per collection: rows do not multiply
            .Include(w => w.Dependencies)
            .Where(w => w.ProjectId == user.ProjectId && w.Type == WorkItemType.Feature && w.Status == WorkItemStatus.Analyzed)
            .ToListAsync(ct);

        var ready = analyzed.Where(w => w.IsPlannable).ToList();
        var readyIds = ready.Select(w => w.Id).ToList();

        var ownerIds = ready.Where(w => w.OwnerClassId is not null).Select(w => w.OwnerClassId!.Value).Distinct().ToList();
        var owners = await db.ClassProfiles.AsNoTracking()
            .Where(c => ownerIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => c.Name, ct);

        var findings = await db.WorkItems.AsNoTracking()
            .Where(w => readyIds.Contains(w.Id))
            .Select(w => new
            {
                w.Id,
                Open = w.Comments.Count(c => c.Source == CommentSource.Criticize && !c.IsDismissed && c.CreatedAt >= w.AnalyzedAt),
            })
            .ToDictionaryAsync(w => w.Id, w => w.Open, ct);

        var dependencyIds = ready.SelectMany(w => w.Dependencies.Select(d => d.DependsOnId)).Distinct().ToList();
        var dependencies = await db.WorkItems.AsNoTracking()
            .Where(w => dependencyIds.Contains(w.Id))
            .ToDictionaryAsync(w => w.Id, w => new { w.Title, w.Status, w.Priority }, ct);

        var items = ready
            .OrderBy(w => w.Priority is null).ThenBy(w => w.Priority).ThenBy(w => w.AnalyzedAt)
            .Select(w => new TodoItem(
                w.Id,
                w.Title,
                w.Priority,
                w.Difficulty,
                w.SchemaImpact,
                w.OwnerClassId is { } o && owners.TryGetValue(o, out var owner) ? owner : null,
                w.TouchesCoreSystem,
                findings.GetValueOrDefault(w.Id),
                w.Dependencies
                    .Where(d => dependencies.ContainsKey(d.DependsOnId))
                    .Select(d => new TodoDependency(d.DependsOnId, dependencies[d.DependsOnId].Title,
                        dependencies[d.DependsOnId].Status, dependencies[d.DependsOnId].Priority))
                    .ToList(),
                w.FeatureFilePath))
            .ToList();

        var notAnalyzed = await db.WorkItems.CountAsync(w => w.ProjectId == user.ProjectId && w.Type == WorkItemType.Feature
            && w.Status == WorkItemStatus.Accepted && !w.AnalysisAwaitingConfirmation, ct);
        var awaitingConfirmation = await db.WorkItems.AsNoTracking()
            .Where(w => w.ProjectId == user.ProjectId && w.AnalysisAwaitingConfirmation)
            .Select(w => new WaitingItem(w.Id, w.Title, null))
            .ToListAsync(ct);

        return new PlanList(
            items,
            awaitingConfirmation,
            notAnalyzed);
    }
}
