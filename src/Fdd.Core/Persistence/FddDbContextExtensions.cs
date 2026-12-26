using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Visions;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.Analysis.Commands.SaveAnalysis;
using Fdd.Core.Settings;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Persistence;

/// <summary>Small reads that many handlers need.</summary>
internal static class FddDbContextExtensions
{
    /// <summary>
    /// Loads a work item in the project for a change: its approvals and its newest document version
    /// (enough to number a new version). Other children are appended without being loaded.
    /// </summary>
    public static Task<WorkItem?> LoadWorkItemForChangeAsync(this FddDbContext db, Guid id, Guid projectId, CancellationToken ct) =>
        db.WorkItems
            .AsSplitQuery() // one query per collection: rows do not multiply
            .Include(w => w.Approvals)
            .Include(w => w.Documents.OrderByDescending(d => d.Version).Take(1))
            .SingleOrDefaultAsync(w => w.Id == id && w.ProjectId == projectId, ct);

    /// <summary>For build, review and completion: approvals, tasks and the newest document version.</summary>
    public static Task<WorkItem?> LoadWorkItemForBuildAsync(this FddDbContext db, Guid id, Guid projectId, CancellationToken ct) =>
        db.WorkItems
            .AsSplitQuery() // one query per collection: rows do not multiply
            .Include(w => w.Approvals)
            .Include(w => w.Tasks)
            .Include(w => w.Documents.OrderByDescending(d => d.Version).Take(1))
            .SingleOrDefaultAsync(w => w.Id == id && w.ProjectId == projectId, ct);

    /// <summary>The project's current vision (the newest), with its criteria, or null when nobody wrote one.</summary>
    public static Task<Vision?> LoadVisionAsync(this FddDbContext db, Guid projectId, CancellationToken ct) =>
        db.Visions.Include(v => v.Criteria).Where(v => v.ProjectId == projectId)
            .OrderByDescending(v => v.CreatedAt).ThenByDescending(v => v.Id).FirstOrDefaultAsync(ct);

    /// <summary>What the owners proposed for a feature holds once it is completed. Returns how many entries became active.</summary>
    public static async Task<int> ActivateEntriesAsync(this FddDbContext db, Guid workItemId, CancellationToken ct)
    {
        var decisions = await db.ClassDecisions.Where(d => d.WorkItemId == workItemId).ToListAsync(ct);
        var notes = await db.ClassNotes.Where(n => n.WorkItemId == workItemId).ToListAsync(ct);
        var activated = decisions.Count(d => d.Status == Domain.Classes.EntryStatus.Proposed)
                        + notes.Count(n => n.Status == Domain.Classes.EntryStatus.Proposed);
        decisions.ForEach(d => d.Activate());
        notes.ForEach(n => n.Activate());
        return activated;
    }

    /// <summary>What is wrong with the schema changes that a design or a build gives, or null.</summary>
    public static async Task<Error?> CheckSchemaChangesAsync(
        this FddDbContext db, IReadOnlyList<ProposedSchemaChange> changes, Guid projectId, CancellationToken ct)
    {
        var classIds = changes.Where(s => s.ClassId is not null).Select(s => s.ClassId!.Value).Distinct().ToList();
        var known = await db.ClassProfiles.CountAsync(c => c.ProjectId == projectId && classIds.Contains(c.Id), ct);
        if (known != classIds.Count)
            return Error.Invalid("A schema change names a class that is not in this project. Find ids with search_classes.");
        return changes.Any(s => string.IsNullOrWhiteSpace(s.Description)) ? Error.Invalid("A schema change has no description.") : null;
    }

    /// <summary>These changes replace the work item's unapplied ones, confirmed. A change that was applied stays.</summary>
    public static async Task ReplaceSchemaChangesAsync(
        this FddDbContext db, Guid workItemId, IReadOnlyList<ProposedSchemaChange> changes, Guid projectId, Guid by, DateTime now, CancellationToken ct)
    {
        foreach (var earlier in await db.SchemaChanges.Where(s => s.WorkItemId == workItemId).ToListAsync(ct))
            earlier.Discard();
        foreach (var change in changes)
        {
            var schemaChange = new Domain.Schema.SchemaChange(projectId, workItemId, change.ClassId, change.Description.Trim(), change.Impact);
            schemaChange.Confirm(by, now);
            db.SchemaChanges.Add(schemaChange);
        }
    }

    public static async Task<ProjectSettings> LoadSettingsAsync(this FddDbContext db, Guid projectId, CancellationToken ct)
    {
        var saved = await db.Settings.AsNoTracking()
            .Where(s => s.ProjectId == projectId)
            .ToDictionaryAsync(s => s.Key, s => s.Value, ct);
        return ProjectSettings.From(saved);
    }

    public static async Task<IReadOnlySet<Guid>> LoadRoleIdsAsync(this FddDbContext db, Guid personId, Guid projectId, CancellationToken ct)
    {
        var ids = await db.PersonRoles.AsNoTracking()
            .Where(pr => pr.PersonId == personId && pr.ProjectId == projectId)
            .Select(pr => pr.RoleId)
            .ToListAsync(ct);
        return ids.ToHashSet();
    }

    /// <summary>
    /// True when the builder is the only developer in the project, so nobody else can review their code: then a fresh
    /// agent reviews it for them.
    /// </summary>
    public static async Task<bool> IsOnlyDeveloperAsync(this FddDbContext db, Guid personId, Guid projectId, CancellationToken ct)
    {
        var developerRoles = Domain.People.BuiltInRoles.All
            .Where(r => r.Name is Domain.People.BuiltInRoles.Developer or Domain.People.BuiltInRoles.SeniorDeveloper)
            .Select(r => r.Id)
            .ToList();
        return !await db.PersonRoles.AnyAsync(
            pr => pr.ProjectId == projectId && pr.PersonId != personId && developerRoles.Contains(pr.RoleId), ct);
    }
}
