using Fdd.Core.Abstractions;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Persistence;
using Fdd.Core.Security;
using Fdd.Core.Settings;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.HandOff.Queries.GetHandOff;

internal sealed class GetHandOffHandler(FddDbContext db, ICurrentUser user, TimeProvider clock, AgentGuard guard)
    : IQueryHandler<GetHandOffQuery, Result<HandOffView>>
{
    private static readonly string[] NeededSteps =
    [
        SettingKeys.AgentsEnabled, SettingKeys.AgentsAnalyze, SettingKeys.AgentsDesign, SettingKeys.AgentsBuild,
        SettingKeys.AgentsCodeReview,
    ];

    public async Task<Result<HandOffView>> Handle(GetHandOffQuery query, CancellationToken ct)
    {
        var settings = await db.LoadSettingsAsync(user.ProjectId, ct);
        var features = db.WorkItems.AsNoTracking().AsSplitQuery()
            .Include(w => w.Approvals).Include(w => w.Dependencies)
            .Where(w => w.ProjectId == user.ProjectId && w.Type == WorkItemType.Feature);

        List<WorkItem> items;
        if (query.Feature is { } wanted)
        {
            var id = Guid.TryParse(wanted.Trim(), out var given) ? given : await IdOf(wanted.Trim(), ct);
            items = await features.Where(w => w.Id == id).ToListAsync(ct);
            if (items.Count == 0)
                return Error.NotFound($"No feature {wanted.Trim()} in this project.");
        }
        else
        {
            items = await features.Where(w => w.VisionId == null && HandOffRules.ApprovedStatuses.Contains(w.Status)).ToListAsync(ct);
        }

        var rules = await HandOffRules.LoadAsync(db, items, settings, await guard.AgentIdsAsync(ct), user.PersonId, clock.GetUtcNow().UtcDateTime, ct);
        return new HandOffView(
            items.OrderBy(w => w.GivenToAgentsAt ?? DateTime.MaxValue).ThenBy(w => w.Priority ?? int.MaxValue).ThenBy(w => w.CreatedAt)
                .Select(w => rules.Check(w)).ToList(),
            Blockers(settings), Pauses(settings),
            new HandOffSettings(settings[SettingKeys.TestCommand], settings[SettingKeys.StyleCommand], settings[SettingKeys.MainBranch],
                settings.FeatureBranches, settings.AgentsMay(SettingKeys.AgentsCompleteFeature), settings.AgentsPauseWhenWaiting));
    }

    /// <summary>The ref is the end of the id, which a database cannot search in the same way on each provider.</summary>
    private async Task<Guid?> IdOf(string reference, CancellationToken ct)
    {
        var ids = await db.WorkItems.AsNoTracking()
            .Where(w => w.ProjectId == user.ProjectId && w.Type == WorkItemType.Feature).Select(w => w.Id).ToListAsync(ct);
        return ids.Where(i => string.Equals(WorkItem.RefFor(i), reference, StringComparison.OrdinalIgnoreCase)).Select(i => (Guid?)i).FirstOrDefault();
    }

    private static List<string> Blockers(ProjectSettings settings)
    {
        var blockers = NeededSteps.Where(key => !settings.AgentsMay(key)).Select(key => $"{key} is false").ToList();
        if (!settings.CodeReviewBeforeCompletion)
            blockers.Add($"{SettingKeys.CodeReviewBeforeCompletion} is false: agents complete only code that other agents reviewed");
        return blockers;
    }

    private static List<string> Pauses(ProjectSettings settings)
    {
        var pauses = new List<string>();
        if (!settings.AgentsMay(SettingKeys.AgentsConfirmAnalysis))
            pauses.Add($"a human confirms an analysis when the project wants it, and decides if an unsure feature touches the core system ({SettingKeys.AgentsConfirmAnalysis} is false)");
        if (!settings.AgentsMay(SettingKeys.AgentsDesignReview))
            pauses.Add($"a senior developer reviews a design when the project wants it ({SettingKeys.AgentsDesignReview} is false)");
        if (!settings.AgentsMay(SettingKeys.AgentsCompleteFeature))
            pauses.Add($"a human approves each finished feature before it goes to the main branch ({SettingKeys.AgentsCompleteFeature} is false)");
        pauses.Add("the agent panel sends a feature to a human when it changes the hosting infrastructure, adds a security risk or changes the coding structure, "
            + $"or when it fails the panel {settings.AgentsMaxReviewRounds} times in a row ({SettingKeys.AgentsMaxReviewRounds})");
        return pauses;
    }
}
