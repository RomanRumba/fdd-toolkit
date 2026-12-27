using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Documents;

/// <summary>
/// For a feature that waits for approval again (a later round, after an update or a material clarification): what
/// changed since the approved version, or since the previous version when none was approved yet. Null otherwise.
/// </summary>
internal static class ApprovalChanges
{
    public static async Task<IReadOnlyDictionary<Guid, DocumentChanges>> For(
        FddDbContext db, IReadOnlyCollection<Guid> workItemIds, CancellationToken ct)
    {
        if (workItemIds.Count == 0)
            return new Dictionary<Guid, DocumentChanges>();

        var again = await db.WorkItems.AsNoTracking()
            .Where(w => workItemIds.Contains(w.Id) && w.Status == WorkItemStatus.WaitingForApproval && w.ApprovalRound > 1)
            .Select(w => w.Id)
            .ToListAsync(ct);
        if (again.Count == 0)
            return new Dictionary<Guid, DocumentChanges>();

        var versions = await db.WorkItemDocuments.AsNoTracking()
            .Where(d => again.Contains(d.WorkItemId))
            .Select(d => new { d.WorkItemId, d.Version, d.IsApprovedVersion })
            .ToListAsync(ct);

        var wanted = new List<(Guid Item, int Base, string Since, int Latest)>();
        foreach (var item in versions.GroupBy(v => v.WorkItemId))
        {
            var latest = item.Max(v => v.Version);
            var approved = item.Where(v => v.IsApprovedVersion && v.Version < latest).Select(v => (int?)v.Version).Max();
            var previous = item.Where(v => v.Version < latest).Select(v => (int?)v.Version).Max();
            if (approved is { } a)
                wanted.Add((item.Key, a, "approved", latest));
            else if (previous is { } p)
                wanted.Add((item.Key, p, "previous", latest));
        }
        if (wanted.Count == 0)
            return new Dictionary<Guid, DocumentChanges>();

        var ids = wanted.Select(w => w.Item).ToList();
        var numbers = wanted.SelectMany(w => new[] { w.Base, w.Latest }).Distinct().ToList();
        var contents = (await db.WorkItemDocuments.AsNoTracking()
                .Where(d => ids.Contains(d.WorkItemId) && numbers.Contains(d.Version))
                .Select(d => new { d.WorkItemId, d.Version, d.Content })
                .ToListAsync(ct))
            .ToDictionary(d => (d.WorkItemId, d.Version), d => d.Content);

        var result = new Dictionary<Guid, DocumentChanges>();
        foreach (var w in wanted)
        {
            if (contents.TryGetValue((w.Item, w.Base), out var old) && contents.TryGetValue((w.Item, w.Latest), out var current))
                result[w.Item] = TextDiff.Compare(w.Base, w.Since, old, w.Latest, current);
        }
        return result;
    }

    private static readonly string[] TechnicalSections = ["Analysis", "Design"];

    /// <summary>
    /// What changed in what the feature must do, from the approved version to the newest one, without the sections that
    /// developers write (Analysis, Design). Null when nothing changed, or when no version was approved.
    /// </summary>
    public static async Task<DocumentChanges?> SinceApproval(FddDbContext db, Guid workItemId, CancellationToken ct)
    {
        var all = db.WorkItemDocuments.AsNoTracking().Where(d => d.WorkItemId == workItemId);
        var approved = await all.Where(d => d.IsApprovedVersion).OrderByDescending(d => d.Version).FirstOrDefaultAsync(ct);
        if (approved is null)
        {
            // Accepted without approvers before the toolkit marked that version: the last one from before the build.
            var started = await db.WorkItems.AsNoTracking().Where(w => w.Id == workItemId).Select(w => w.BuildStartedAt).SingleOrDefaultAsync(ct);
            approved = await all.Where(d => d.CreatedAt <= started).OrderByDescending(d => d.Version).FirstOrDefaultAsync(ct);
        }
        var latest = await all.OrderByDescending(d => d.Version).FirstOrDefaultAsync(ct);
        if (approved is null || latest is null || latest.Version <= approved.Version)
            return null;
        var changes = TextDiff.Compare(approved.Version, "approved", WithoutTechnicalSections(approved.Content), latest.Version, WithoutTechnicalSections(latest.Content));
        return changes.LinesAdded + changes.LinesRemoved == 0 ? null : changes;
    }

    internal static string WithoutTechnicalSections(string content)
    {
        var kept = new List<string>();
        var skipping = false;
        var inCode = false;
        foreach (var line in content.Replace("\r\n", "\n").Split((char)10))
        {
            if (line.TrimStart().StartsWith("```", StringComparison.Ordinal))
                inCode = !inCode;
            else if (!inCode && (line.StartsWith("## ", StringComparison.Ordinal) || line.StartsWith("# ", StringComparison.Ordinal)))
                skipping = TechnicalSections.Contains(line.TrimStart((char)35).Trim(), StringComparer.OrdinalIgnoreCase);
            if (!skipping && line.Trim().Length > 0)
                kept.Add(line.TrimEnd());
        }
        return string.Join((char)10, kept);
    }

    public static async Task<DocumentChanges?> For(FddDbContext db, Guid workItemId, CancellationToken ct) =>
        (await For(db, [workItemId], ct)).GetValueOrDefault(workItemId);
}
