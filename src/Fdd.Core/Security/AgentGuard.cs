using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Persistence;
using Fdd.Core.Settings;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Security;

/// <summary>
/// The limits for AI agents (people of kind agent): the kill switch and the per-step agent settings. Humans pass
/// every check. Used by <see cref="Behaviors.AgentPolicyBehavior{TCommand, TResult}"/> for commands, and by handlers
/// whose step depends on the data (claim_job).
/// </summary>
internal sealed class AgentGuard(FddDbContext db, ICurrentUser user)
{
    private bool? _isAgent;

    /// <summary>The agent setting that controls a queued job.</summary>
    public static string? StepForJob(string job) => job switch
    {
        Domain.WorkItems.WorkItem.AnalyzeJob => SettingKeys.AgentsAnalyze,
        Domain.WorkItems.WorkItem.DesignJob => SettingKeys.AgentsDesign,
        Domain.WorkItems.WorkItem.BuildJob => SettingKeys.AgentsBuild,
        Domain.WorkItems.WorkItem.ReviewJob => SettingKeys.AgentsCodeReview,
        Domain.WorkItems.WorkItem.CompleteJob => SettingKeys.AgentsCompleteFeature,
        Domain.WorkItems.WorkItem.AssessJob or Domain.WorkItems.WorkItem.FixJob => SettingKeys.AgentsBugs,
        Domain.WorkItems.WorkItem.ReviseJob => SettingKeys.AgentsClarifyFeature,
        _ => null,
    };

    /// <summary>The agent setting that lets a panel of agents decide a review gate.</summary>
    public static string StepForGate(Domain.WorkItems.ReviewGate gate) => gate switch
    {
        Domain.WorkItems.ReviewGate.Feature => SettingKeys.AgentsApproveFeature,
        Domain.WorkItems.ReviewGate.Analysis => SettingKeys.AgentsConfirmAnalysis,
        Domain.WorkItems.ReviewGate.Design => SettingKeys.AgentsDesignReview,
        _ => SettingKeys.AgentsCodeReview,
    };

    /// <summary>The agent setting for a job on an item: for a panel job, the setting of the gate it decides. Needs approvals loaded.</summary>
    public static string? StepFor(Domain.WorkItems.WorkItem item, string job, ProjectSettings settings, IReadOnlySet<Guid> agentIds) =>
        Domain.WorkItems.WorkItem.IsPanelJob(job)
            ? item.PendingGate(settings, agentIds) is { } gate ? StepForGate(gate) : null
            : job == Domain.WorkItems.WorkItem.CompleteJob && item.ResultApprovedAt is not null ? null // a human decided it
            : StepForJob(job);

    public const string GateRefusal =
        "An agent does not decide a review gate alone. A panel of fresh agents, the experts of that gate, decides it: next_job gives the panel jobs, and each expert records record_panel_verdict.";

    /// <summary>The agents in the project's records (agents are people of kind agent).</summary>
    public async Task<IReadOnlySet<Guid>> AgentIdsAsync(CancellationToken ct) =>
        (await db.People.AsNoTracking().Where(p => p.Kind == PersonKind.Agent).Select(p => p.Id).ToListAsync(ct)).ToHashSet();

    /// <summary>
    /// Null when the agent recorded a hand-off on the item since it claimed the job (or, with no claim of its own, since
    /// the item last changed status); else why the stage cannot end yet.
    /// </summary>
    public async Task<Error?> HandoffMissingAsync(Guid workItemId, CancellationToken ct)
    {
        var item = await db.WorkItems.AsNoTracking().Where(w => w.Id == workItemId && w.ProjectId == user.ProjectId)
            .Select(w => new { w.ClaimedById, w.ClaimedAt }).SingleOrDefaultAsync(ct);
        if (item is null)
            return null; // the handler says it is not found
        var since = item.ClaimedById == user.PersonId && item.ClaimedAt is { } claimed
            ? claimed
            : await db.WorkItemStatusHistory.AsNoTracking().Where(h => h.WorkItemId == workItemId)
                .MaxAsync(h => (DateTime?)h.CreatedAt, ct) ?? DateTime.MinValue;
        var recorded = await db.WorkItemComments.AsNoTracking().AnyAsync(c => c.WorkItemId == workItemId
            && c.Source == Domain.WorkItems.CommentSource.Handoff && c.AuthorId == user.PersonId && c.CreatedAt >= since, ct);
        return recorded ? null : Error.Invalid(
            "Record a hand-off first (record_handoff): the next stage starts with a fresh agent that knows only what you write. Then do this again.");
    }

    public static string EscalatedMessage(int rejectedReviews) =>
        $"Agents failed the code review of this feature {rejectedReviews} times ({SettingKeys.AgentsMaxReviewRounds}). A human builds it now.";

    /// <summary>The agent steps the caller may do: all for a human, none when agents are off.</summary>
    public async Task<Func<string?, bool>> AllowedStepsAsync(ProjectSettings settings, CancellationToken ct)
    {
        if (!await IsAgentAsync(ct))
            return _ => true;
        if (!settings.AgentsMay(SettingKeys.AgentsEnabled))
            return _ => false;
        return step => step is null || settings.AgentsMay(step);
    }

    public async Task<bool> IsAgentAsync(CancellationToken ct) =>
        _isAgent ??= await db.People.AsNoTracking()
            .Where(p => p.Id == user.PersonId)
            .Select(p => (PersonKind?)p.Kind)
            .SingleOrDefaultAsync(ct) == PersonKind.Agent;

    /// <summary>Null when the caller may go on; else why an agent is refused.</summary>
    public async Task<Error?> CheckAsync(string? agentStepKey, CancellationToken ct)
    {
        if (!await IsAgentAsync(ct))
            return null;
        var settings = await db.LoadSettingsAsync(user.ProjectId, ct);
        if (!settings.AgentsMay(SettingKeys.AgentsEnabled))
            return Error.Denied($"Agents are turned off in this project ({SettingKeys.AgentsEnabled} is false). Stop; a human continues.");
        if (agentStepKey is not null && !settings.AgentsMay(agentStepKey))
            return Error.Denied(
                $"Agents may not {SettingKeys.AgentSteps[agentStepKey]} in this project ({agentStepKey} is false). Leave this step for a human.");
        return null;
    }
}
