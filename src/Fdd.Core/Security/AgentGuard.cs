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
        _ => null,
    };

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
