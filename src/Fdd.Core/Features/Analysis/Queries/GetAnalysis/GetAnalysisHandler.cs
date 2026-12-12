using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Schema;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Analysis.Queries.GetAnalysis;

internal sealed class GetAnalysisHandler(FddDbContext db, ICurrentUser user) : IQueryHandler<GetAnalysisQuery, Result<AnalysisView>>
{
    public async Task<Result<AnalysisView>> Handle(GetAnalysisQuery query, CancellationToken ct)
    {
        var item = await db.WorkItems.AsNoTracking()
            .AsSplitQuery() // one query per collection: rows do not multiply
            .Include(w => w.Requirements)
            .Include(w => w.Classes)
            .Include(w => w.Dependencies)
            .SingleOrDefaultAsync(w => w.Id == query.WorkItemId && w.ProjectId == user.ProjectId, ct);
        if (item is null)
            return Error.NotFound($"No work item {query.WorkItemId} in this project.");

        var classIds = item.Classes.Select(c => c.ClassProfileId).ToList();
        var classNames = await db.ClassProfiles.AsNoTracking()
            .Where(c => classIds.Contains(c.Id) || c.Id == item.OwnerClassId)
            .ToDictionaryAsync(c => c.Id, c => c.Name, ct);

        var changes = await SchemaChangeReader.Read(db,
            db.SchemaChanges.Where(s => s.WorkItemId == item.Id && s.Status != SchemaChangeStatus.Discarded), ct);

        var dependencyIds = item.Dependencies.Select(d => d.DependsOnId).ToList();
        var dependencyItems = await db.WorkItems.AsNoTracking()
            .Where(w => dependencyIds.Contains(w.Id))
            .ToDictionaryAsync(w => w.Id, w => new { w.Title, w.Status }, ct);

        return new AnalysisView(
            item.Id,
            item.Status,
            IsAnalyzed: item.AnalyzedAt is not null,
            item.AnalysisAwaitingConfirmation,
            item.IsStale,
            item.AnalyzedById,
            item.AnalyzedAt,
            item.Requirements.OrderBy(r => r.Order).Select(r => new RequirementView(r.Order, r.Kind, r.Text)).ToList(),
            item.OwnerClassId is { } owner && classNames.TryGetValue(owner, out var ownerName) ? new ClassRef(owner, ownerName) : null,
            classIds.Where(classNames.ContainsKey).Select(id => new ClassRef(id, classNames[id])).OrderBy(c => c.Name).ToList(),
            changes,
            item.Dependencies.Select(d => new DependencyView(d.DependsOnId,
                dependencyItems.TryGetValue(d.DependsOnId, out var dep) ? dep.Title : "?",
                dep?.Status ?? WorkItemStatus.Cancelled, d.Reason)).ToList(),
            item.SchemaImpact,
            item.Difficulty,
            new CoreAssessment(item.TouchesCoreSystem, item.CoreNeedsConfirmation, item.CoreLikelihood, item.CoreReasons));
    }
}

/// <summary>Shared by GetAnalysis and ListSchemaChanges: schema changes with their work item and class names.</summary>
internal static class SchemaChangeReader
{
    public static Task<List<SchemaChangeView>> Read(FddDbContext db, IQueryable<SchemaChange> changes, CancellationToken ct) =>
        (from s in changes.AsNoTracking()
         join w in db.WorkItems.AsNoTracking() on s.WorkItemId equals w.Id
         join c in db.ClassProfiles.AsNoTracking() on s.ClassProfileId equals c.Id into cls
         from c in cls.DefaultIfEmpty()
         orderby s.CreatedAt
         select new SchemaChangeView(s.Id, s.WorkItemId, w.Title, s.ClassProfileId, c == null ? null : c.Name, s.Description, s.Impact, s.Status))
        .ToListAsync(ct);
}
