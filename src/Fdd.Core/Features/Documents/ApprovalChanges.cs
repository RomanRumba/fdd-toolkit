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

    public static async Task<DocumentChanges?> For(FddDbContext db, Guid workItemId, CancellationToken ct) =>
        (await For(db, [workItemId], ct)).GetValueOrDefault(workItemId);
}
