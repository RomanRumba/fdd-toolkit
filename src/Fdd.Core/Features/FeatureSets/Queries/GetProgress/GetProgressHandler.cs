using Fdd.Core.Abstractions;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.FeatureSets.Queries.GetProgress;

internal sealed class GetProgressHandler(FddDbContext db, ICurrentUser user, TimeProvider clock)
    : IQueryHandler<GetProgressQuery, Result<ProgressReport>>
{
    private const string NoSet = "(no feature set)";

    public async Task<Result<ProgressReport>> Handle(GetProgressQuery query, CancellationToken ct)
    {
        var project = user.ProjectId;
        var sets = await db.FeatureSets.AsNoTracking().Where(s => s.ProjectId == project).ToListAsync(ct);
        if (query.FeatureSetId is { } only && sets.All(s => s.Id != only))
            return Error.NotFound($"No feature set {only} in this project.");

        var settings = await db.LoadSettingsAsync(project, ct);
        var inScope = db.WorkItems.AsNoTracking().Where(w => w.ProjectId == project && w.Type == WorkItemType.Feature
            && (query.FeatureSetId == null || w.FeatureSetId == query.FeatureSetId));

        // FDD's features list holds approved features. Proposals (drafts, and features waiting for approval) are not on
        // it yet: they are counted apart, so they stay visible without changing anyone's percentage.
        var features = await inScope
            .AsSplitQuery() // one query per collection: rows do not multiply
            .Include(w => w.Approvals.Where(a => a.Stage == ApprovalStage.Feature || a.Stage == ApprovalStage.DesignReview || a.Stage == ApprovalStage.CodeReview))
            .Include(w => w.Tasks)
            .Include(w => w.StatusHistory.Where(h => h.To == WorkItemStatus.Accepted))
            .Where(w => w.Status != WorkItemStatus.Draft && w.Status != WorkItemStatus.WaitingForApproval
                && w.Status != WorkItemStatus.Rejected && w.Status != WorkItemStatus.Cancelled)
            .OrderBy(w => w.Priority == null).ThenBy(w => w.Priority).ThenBy(w => w.CreatedAt)
            .ToListAsync(ct);
        var proposed = (await inScope
                .Where(w => w.Status == WorkItemStatus.Draft || w.Status == WorkItemStatus.WaitingForApproval)
                .Select(w => w.FeatureSetId)
                .ToListAsync(ct))
            .GroupBy(s => s ?? Guid.Empty)
            .ToDictionary(g => g.Key, g => g.Count());

        var people = sets.Select(s => s.ChiefProgrammerId).Concat(features.Select(f => f.ClaimedById)).OfType<Guid>().Distinct().ToList();
        var names = await db.People.AsNoTracking().Where(p => people.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Name, ct);
        var setNames = sets.ToDictionary(s => s.Id, s => s.Name);

        var progress = features.Select(f =>
        {
            var milestones = FeatureProgress.For(f, settings);
            return new FeatureProgressView(
                f.Id, f.Ref, f.Title, f.Status, FeatureProgress.Percent(milestones),
                milestones.FirstOrDefault(m => m.Applies && !m.Reached)?.Milestone,
                f.FeatureSetId is { } s ? setNames.GetValueOrDefault(s) : null,
                f.Priority,
                f.ClaimedById is { } c ? names.GetValueOrDefault(c) : null,
                f.Tasks.Count(t => t.Status is WorkItemTaskStatus.Done or WorkItemTaskStatus.Skipped),
                f.Tasks.Count,
                milestones.Where(m => m.Applies && m.Reached).ToDictionary(m => m.Milestone, m => m.ReachedAt));
        }).ToList();
        var bySet = progress.Zip(features).GroupBy(p => p.Second.FeatureSetId).ToDictionary(g => g.Key ?? Guid.Empty, g => g.Select(p => p.First).ToList());

        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var setProgress = sets
            .Where(s => query.FeatureSetId is null || s.Id == query.FeatureSetId)
            .Select(s => (s.SubjectArea, Box: Box(s, bySet.GetValueOrDefault(s.Id) ?? [], proposed.GetValueOrDefault(s.Id), names, today)))
            .ToList();
        if (query.FeatureSetId is null && (bySet.ContainsKey(Guid.Empty) || proposed.ContainsKey(Guid.Empty)))
            setProgress.Add((null, Box(null, bySet.GetValueOrDefault(Guid.Empty) ?? [], proposed.GetValueOrDefault(Guid.Empty), names, today)));

        var areas = setProgress
            .GroupBy(s => s.SubjectArea)
            .OrderBy(g => g.Key is null).ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .Select(g => new SubjectAreaProgress(
                g.Key,
                Average(g.SelectMany(s => bySetFor(s.Box))),
                g.Select(s => s.Box)
                    .OrderBy(b => b.Id is null).ThenBy(b => b.PlannedFinish ?? "9999").ThenBy(b => b.Name, StringComparer.OrdinalIgnoreCase)
                    .ToList()))
            .ToList();

        IEnumerable<int> bySetFor(FeatureSetProgress box) => (bySet.GetValueOrDefault(box.Id ?? Guid.Empty) ?? []).Select(p => p.Percent);

        return new ProgressReport(
            Average(progress.Select(p => p.Percent)),
            progress.Count,
            progress.Count(p => p.Percent == 100),
            progress.Count(p => Started(p) && p.Percent < 100),
            progress.Count(p => !Started(p)),
            proposed.Values.Sum(),
            setProgress.Count(s => s.Box.State == ParkingLotState.Late),
            areas,
            query.Details || query.FeatureSetId is not null ? progress : null);
    }

    /// <summary>
    /// Started means past the domain walkthrough: every feature on the list has that (it was approved), so a set of
    /// approved features nobody designs yet reads as not started.
    /// </summary>
    private static bool Started(FeatureProgressView feature) => feature.Percent > FeatureProgress.Weights[0].Weight;

    private static FeatureSetProgress Box(FeatureSet? set, List<FeatureProgressView> features, int proposed, Dictionary<Guid, string> names, DateOnly today)
    {
        var percent = Average(features.Select(f => f.Percent));
        var state = features.Count == 0 ? ParkingLotState.Empty
            : features.All(f => f.Percent == 100) ? ParkingLotState.Completed
            : set is not null && set.IsLate(percent, today) ? ParkingLotState.Late
            : !features.Any(Started) ? ParkingLotState.NotStarted
            : ParkingLotState.InProgress;
        return new FeatureSetProgress(
            set?.Id,
            set?.Name ?? NoSet,
            set?.ChiefProgrammerId is { } c ? names.GetValueOrDefault(c) : null,
            set?.PlannedFinish?.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture),
            percent,
            features.Count,
            features.Count(f => f.Percent == 100),
            features.Count(f => Started(f) && f.Percent < 100),
            features.Count(f => !Started(f)),
            proposed,
            state);
    }

    /// <summary>The average, rounded down, so a set shows 100 only when every feature is completed.</summary>
    private static int Average(IEnumerable<int> percents)
    {
        var list = percents.ToList();
        return list.Count == 0 ? 0 : (int)Math.Floor(list.Average());
    }
}
