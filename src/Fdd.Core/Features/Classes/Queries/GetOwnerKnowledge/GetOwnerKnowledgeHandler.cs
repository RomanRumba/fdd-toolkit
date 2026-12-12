using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Classes;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Classes.Queries.GetOwnerKnowledge;

internal sealed class GetOwnerKnowledgeHandler(FddDbContext db, ICurrentUser user, TimeProvider clock)
    : IQueryHandler<GetOwnerKnowledgeQuery, Result<ClassKnowledge>>
{
    private const int FallbackCount = 5;

    private static readonly WorkItemStatus[] Finished =
        [WorkItemStatus.Completed, WorkItemStatus.Rejected, WorkItemStatus.Cancelled, WorkItemStatus.Verified];

    public async Task<Result<ClassKnowledge>> Handle(GetOwnerKnowledgeQuery query, CancellationToken ct)
    {
        var profile = await db.ClassProfiles.AsNoTracking()
            .SingleOrDefaultAsync(c => c.Id == query.ClassId && c.ProjectId == user.ProjectId, ct);
        if (profile is null)
            return Error.NotFound($"No class {query.ClassId} in this project.");

        var settings = await db.LoadSettingsAsync(user.ProjectId, ct);
        var windowStart = clock.GetUtcNow().UtcDateTime.AddDays(-settings.ClassKnowledgeWindowDays);

        var entries = await LoadCurrentEntries(profile.Id, ct);

        // Work items that touched the same classes as the current one (not the current one itself).
        var related = new HashSet<Guid>();
        if (query.CurrentWorkItemId is { } current)
        {
            var classesOfCurrent = db.WorkItemClasses.Where(wc => wc.WorkItemId == current).Select(wc => wc.ClassProfileId);
            related = (await db.WorkItemClasses.AsNoTracking()
                    .Where(wc => classesOfCurrent.Contains(wc.ClassProfileId) && wc.WorkItemId != current)
                    .Select(wc => wc.WorkItemId)
                    .Distinct()
                    .ToListAsync(ct))
                .ToHashSet();
        }

        var pinned = entries.Where(e => e.IsPinned).ToList();
        var rest = entries.Where(e => !e.IsPinned).ToList();
        var recent = rest.Where(e => e.CreatedAt >= windowStart).ToList();
        var fellBack = recent.Count == 0;
        if (fellBack)
            recent = rest.OrderByDescending(e => e.CreatedAt).Take(FallbackCount).ToList();
        var shown = recent.Select(e => e.Id).ToHashSet();
        var relatedEntries = rest.Where(e => !shown.Contains(e.Id) && e.WorkItemId is { } w && related.Contains(w)).ToList();

        return new ClassKnowledge(
            profile.Id, profile.Name, profile.Origin, profile.Version, profile.Summary,
            profile.Definition.Length == 0 ? [] : profile.Definition.Split('\n'),
            settings.ClassKnowledgeWindowDays,
            fellBack,
            pinned,
            recent.OrderBy(e => e.CreatedAt).ToList(),
            relatedEntries.OrderBy(e => e.CreatedAt).ToList(),
            await LoadInFlight(profile.Id, query.CurrentWorkItemId, ct));
    }

    private async Task<List<KnowledgeEntry>> LoadCurrentEntries(Guid classId, CancellationToken ct)
    {
        var hidden = new[] { EntryStatus.Superseded, EntryStatus.Discarded };

        var decisions = await db.ClassDecisions.AsNoTracking()
            .Where(d => d.ClassProfileId == classId && !hidden.Contains(d.Status))
            .Select(d => new KnowledgeEntry(d.Id, "decision", d.Text, d.Reason, d.Status, d.Author, d.WorkItemId, d.IsPinned, d.CreatedAt))
            .ToListAsync(ct);
        var notes = await db.ClassNotes.AsNoTracking()
            .Where(n => n.ClassProfileId == classId && !hidden.Contains(n.Status))
            .Select(n => new KnowledgeEntry(n.Id, "note", n.Text, n.Reason, n.Status, n.Author, n.WorkItemId, n.IsPinned, n.CreatedAt))
            .ToListAsync(ct);
        var changes = await db.ClassChanges.AsNoTracking()
            .Where(c => c.ClassProfileId == classId)
            .Select(c => new KnowledgeEntry(c.Id, "change", c.Text, null, null, c.Author, c.WorkItemId, c.IsPinned, c.CreatedAt))
            .ToListAsync(ct);

        return [.. decisions, .. notes, .. changes];
    }

    /// <summary>Other unfinished work items on the class: touching it, or with proposed decisions on it.</summary>
    private async Task<List<InFlightWork>> LoadInFlight(Guid classId, Guid? current, CancellationToken ct)
    {
        var proposed = await db.ClassDecisions.AsNoTracking()
            .Where(d => d.ClassProfileId == classId && d.Status == EntryStatus.Proposed && d.WorkItemId != null)
            .Select(d => new { WorkItemId = d.WorkItemId!.Value, d.Text })
            .ToListAsync(ct);
        var touching = await db.WorkItemClasses.AsNoTracking()
            .Where(wc => wc.ClassProfileId == classId)
            .Select(wc => wc.WorkItemId)
            .ToListAsync(ct);

        var ids = touching.Concat(proposed.Select(p => p.WorkItemId)).Where(id => id != current).Distinct().ToList();
        var items = await db.WorkItems.AsNoTracking()
            .Where(w => ids.Contains(w.Id) && w.ProjectId == user.ProjectId && !Finished.Contains(w.Status))
            .Select(w => new { w.Id, w.Title, w.Status })
            .ToListAsync(ct);

        return items
            .OrderBy(w => w.Title)
            .Select(w => new InFlightWork(w.Id, w.Title, w.Status,
                proposed.Where(p => p.WorkItemId == w.Id).Select(p => p.Text).ToList()))
            .ToList();
    }
}
