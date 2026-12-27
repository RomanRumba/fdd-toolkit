using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Persistence;
using Fdd.Core.Security;
using Fdd.Core.Settings;
using Microsoft.EntityFrameworkCore;
using static System.FormattableString;

namespace Fdd.Core.Features.HandOff;

using Queries.GetHandOff;

/// <summary>
/// Which approved features a hand-off takes. One place, so the queue (next_job) and the list that the runner and the
/// user see (get_hand_off) never disagree.
/// </summary>
internal sealed class HandOffRules
{
    /// <summary>The statuses from the approval to the completion.</summary>
    public static readonly WorkItemStatus[] ApprovedStatuses =
    [
        WorkItemStatus.Accepted, WorkItemStatus.NeedsClarification, WorkItemStatus.Analyzed, WorkItemStatus.InDesign,
        WorkItemStatus.InBuild, WorkItemStatus.InReview,
    ];

    private readonly ProjectSettings _settings;
    private readonly IReadOnlySet<Guid> _agentIds;
    private readonly IReadOnlyDictionary<Guid, WorkItem> _needed;
    private readonly Guid _me;
    private readonly DateTime _now;

    private HandOffRules(ProjectSettings settings, IReadOnlySet<Guid> agentIds, IReadOnlyDictionary<Guid, WorkItem> needed, Guid me, DateTime now) =>
        (_settings, _agentIds, _needed, _me, _now) = (settings, agentIds, needed, me, now);

    /// <summary>Loads what the rules need for these items (approvals and dependencies loaded).</summary>
    public static async Task<HandOffRules> LoadAsync(
        FddDbContext db, IReadOnlyList<WorkItem> items, ProjectSettings settings, IReadOnlySet<Guid> agentIds, Guid me, DateTime now, CancellationToken ct)
    {
        var needed = items.SelectMany(w => w.Dependencies.Select(d => d.DependsOnId)).Distinct().ToList();
        var features = needed.Count == 0 ? [] : await db.WorkItems.AsNoTracking().Include(w => w.Approvals)
            .Where(w => needed.Contains(w.Id)).ToDictionaryAsync(w => w.Id, ct);
        return new HandOffRules(settings, agentIds, features, me, now);
    }

    public HandOffFeature Check(WorkItem item)
    {
        HandOffFeature Is(HandOffState state, string? reason, string? job = null) =>
            new(item.Id, item.Ref, item.Title, item.Status, item.Version, state, job, reason, item.IsClaimedAt(_now),
                item.IsBuiltAndReviewed(_settings), item.AsBuilt, Needs(item));

        if (WorkItemTransitions.FinishedStatuses.Contains(item.Status))
            return Is(HandOffState.Finished, null);
        if (!ApprovedStatuses.Contains(item.Status))
            return Is(HandOffState.NotApproved, $"it is not approved yet ({item.Status})");
        if (item.VisionId is not null)
            return Is(HandOffState.WaitsForHuman, "it is a feature of the vision: fdd agent loop builds it");
        if (item.Status == WorkItemStatus.NeedsClarification)
            return Is(HandOffState.WaitsForHuman, $"a question waits for an answer: /clarify-feature {item.Ref}");

        // The caller goes on with its own claim when it is an agent. A claim of the human who asks also keeps agents away.
        if (item.IsClaimedAt(_now) && !(item.ClaimedById == _me && _agentIds.Contains(_me)))
            return Is(HandOffState.AtWork, Invariant($"somebody works on it (claimed until {item.ClaimExpiresAt:yyyy-MM-dd HH:mm} UTC). The one who claimed it can release it"));
        if (item.WaitsForHuman is { } need)
        {
            return Is(HandOffState.WaitsForHuman, need == HumanNeed.Answer
                ? $"an agent asks: {item.WaitsForHumanReason} (answer with a comment)"
                : $"agents left it: {item.WaitsForHumanReason} (write a comment, or give it to agents again: /hand-off {item.Ref})");
        }
        // A claim that expired, or code that went to a review, is not a hand-off: the human can have changes that nobody else sees.
        if (item.IsHumansBuild(_agentIds))
            return Is(HandOffState.WaitsForHuman, $"a human builds it. To give it to agents: /hand-off {item.Ref}");

        if (item.IsWaitingForHumanReview(_settings, _agentIds))
            return Is(HandOffState.WaitsForHuman, $"the agent panel asks a human to decide the {WorkItem.GateName(item.PendingGate(_settings, _agentIds)!.Value)}");
        if (item.AgentJob(_settings, _agentIds) is not { } job)
            return Is(HandOffState.WaitsForHuman, "a human continues it");
        if (job == WorkItem.CompleteJob && item.ResultApprovedAt is null && !_settings.AgentsMay(SettingKeys.AgentsCompleteFeature))
            return Is(HandOffState.WaitsForApproval, $"it is built and its review passed. Test it, then approve it: /hand-off approve {item.Ref}");
        if (AgentGuard.StepFor(item, job, _settings, _agentIds) is { } step && !_settings.AgentsMay(step))
            return Is(HandOffState.WaitsForHuman, $"agents may not {SettingKeys.AgentSteps[step]} ({step} is false)");
        if (job == WorkItem.BuildJob && item.IsEscalatedFromAgents(_settings))
            return Is(HandOffState.WaitsForHuman, $"agents failed its code review {item.RejectedCodeReviews} times ({SettingKeys.AgentsMaxReviewRounds})");

        // The code of the features it builds on must exist first. The analysis finds these features, so it does not wait.
        if (job is WorkItem.DesignJob or WorkItem.BuildJob
            && Needs(item).Where(n => !n.IsBuilt).ToList() is { Count: > 0 } open)
        {
            return Is(HandOffState.WaitsForFeature,
                "it builds on " + string.Join(", ", open.Select(n => $"{n.Ref} \"{n.Title}\"")) + ", which is not built yet");
        }
        return Is(HandOffState.Ready, null, job);
    }

    /// <summary>The features whose code it builds on. A cancelled one is no longer needed. Built: finished, or its code review passed.</summary>
    private List<NeededFeature> Needs(WorkItem item) => item.Dependencies
        .Select(d => _needed.GetValueOrDefault(d.DependsOnId)).OfType<WorkItem>()
        .Where(w => w.Status == WorkItemStatus.Completed || !WorkItemTransitions.FinishedStatuses.Contains(w.Status))
        .Select(w => new NeededFeature(w.Ref, w.Title, w.Status == WorkItemStatus.Completed || w.IsBuiltAndReviewed(_settings), w.DeliveredIn is not null))
        .ToList();
}
