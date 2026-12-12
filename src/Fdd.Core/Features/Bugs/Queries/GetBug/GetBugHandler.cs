using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Schema;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.Analysis.Queries.GetAnalysis;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Bugs.Queries.GetBug;

internal sealed class GetBugHandler(FddDbContext db, ICurrentUser user) : IQueryHandler<GetBugQuery, Result<BugView>>
{
    public async Task<Result<BugView>> Handle(GetBugQuery query, CancellationToken ct)
    {
        var bug = await db.WorkItems.AsNoTracking()
            .AsSplitQuery() // one query per collection: rows do not multiply
            .Include(w => w.Classes)
            .Include(w => w.Documents.OrderByDescending(d => d.Version).Take(1))
            .SingleOrDefaultAsync(w => w.Id == query.WorkItemId && w.ProjectId == user.ProjectId && w.Type == WorkItemType.Bug, ct);
        if (bug is null)
            return Error.NotFound($"No bug {query.WorkItemId} in this project.");

        var reporter = await db.People.Where(p => p.Id == bug.AuthorId).Select(p => p.Name).SingleOrDefaultAsync(ct);
        var classIds = bug.Classes.Select(c => c.ClassProfileId).ToList();
        var names = await db.ClassProfiles.AsNoTracking()
            .Where(c => classIds.Contains(c.Id) || c.Id == bug.OwnerClassId)
            .ToDictionaryAsync(c => c.Id, c => c.Name, ct);
        var changes = await SchemaChangeReader.Read(db,
            db.SchemaChanges.Where(s => s.WorkItemId == bug.Id && s.Status != SchemaChangeStatus.Discarded), ct);
        var links = await (
                from m in db.ExternalSyncMap.AsNoTracking()
                join c in db.ExternalConnections.AsNoTracking() on m.ConnectionId equals c.Id
                where m.WorkItemId == bug.Id
                select new ExternalLinkView(c.Name, m.ExternalId, m.ExternalUrl))
            .ToListAsync(ct);
        var report = bug.Documents.MaxBy(d => d.Version);
        var asker = bug.ReporterQuestionById is { } askerId
            ? await db.People.AsNoTracking().Where(p => p.Id == askerId).Select(p => p.Name).SingleOrDefaultAsync(ct)
            : null;

        return new BugView(
            bug.Id, bug.Ref, bug.Title, bug.Description, bug.Status, bug.Severity, reporter,
            report?.Version, report?.Content, bug.BugAssessment,
            bug.OwnerClassId is { } o && names.TryGetValue(o, out var owner) ? new ClassRef(o, owner) : null,
            classIds.Where(names.ContainsKey).Select(id => new ClassRef(id, names[id])).OrderBy(c => c.Name).ToList(),
            changes,
            new CoreAssessment(bug.TouchesCoreSystem, bug.CoreNeedsConfirmation, bug.CoreLikelihood, bug.CoreReasons),
            bug.BugFixSummary,
            bug.RelatedFeatureId,
            links,
            WorkItemTransitions.AllowedFrom(bug.Type, bug.Status),
            bug.ReporterQuestion is { } question
                ? new OpenQuestion(question, asker ?? "unknown", bug.ReporterQuestionAt!.Value)
                : null);
    }
}
