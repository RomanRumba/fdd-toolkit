using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Visions;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Persistence;
using Fdd.Core.Settings;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Visions.Queries.GetVision;

internal sealed class GetVisionHandler(FddDbContext db, ICurrentUser user) : IQueryHandler<GetVisionQuery, Result<VisionView>>
{
    private static readonly string[] NeededSteps =
    [
        SettingKeys.AgentsEnabled, SettingKeys.AgentsAddFeature, SettingKeys.AgentsAnalyze, SettingKeys.AgentsDesign,
        SettingKeys.AgentsBuild, SettingKeys.AgentsCodeReview, SettingKeys.AgentsCompleteFeature,
    ];

    public async Task<Result<VisionView>> Handle(GetVisionQuery query, CancellationToken ct)
    {
        if (await db.LoadVisionAsync(user.ProjectId, ct) is not { } vision)
            return Error.NotFound("This project has no vision. A human writes one with /vision.");
        var settings = await db.LoadSettingsAsync(user.ProjectId, ct);
        var items = await db.WorkItems.AsNoTracking().Where(w => w.VisionId == vision.Id).OrderBy(w => w.CreatedAt).ToListAsync(ct);

        var blockers = NeededSteps.Where(key => !settings.AgentsMay(key)).Select(key => $"{key} is false").ToList();
        if (!settings.CodeReviewBeforeCompletion)
            blockers.Add($"{SettingKeys.CodeReviewBeforeCompletion} is false: agents complete only code that another agent reviewed");

        var pauses = new List<string>();
        if (settings.MinimumApprovals > 0 && !settings.AgentsMay(SettingKeys.AgentsApproveFeature))
            pauses.Add($"a human approves each feature ({SettingKeys.MinimumApprovals}, {SettingKeys.AgentsApproveFeature})");
        if (settings.ConfirmAnalysisResults && !settings.AgentsMay(SettingKeys.AgentsConfirmAnalysis))
            pauses.Add($"a human confirms each analysis ({SettingKeys.ConfirmAnalysisResults}, {SettingKeys.AgentsConfirmAnalysis})");
        if (!settings.AgentsMay(SettingKeys.AgentsConfirmAnalysis))
            pauses.Add($"a human decides when it is not clear if a feature touches the core system ({SettingKeys.AgentsConfirmAnalysis})");
        if (!settings.AgentsMay(SettingKeys.AgentsDesignReview))
            pauses.Add(settings.DesignReviewBeforeBuild
                ? $"a senior developer reviews each design ({SettingKeys.DesignReviewBeforeBuild}, {SettingKeys.AgentsDesignReview})"
                : $"a senior developer reviews the design of each feature that touches the core system ({SettingKeys.AgentsDesignReview})");
        // Agents decide the other gates as a panel of three; the panel can still send a feature to a human.
        pauses.Add("the agent panel sends a feature to a human when it changes the hosting infrastructure, adds a security risk or changes the coding structure, "
            + $"or when it fails the panel {settings.AgentsMaxReviewRounds} times in a row ({SettingKeys.AgentsMaxReviewRounds})");

        return new VisionView(vision.Id, vision.Ref, vision.Title, vision.Status, vision.Content,
            vision.Criteria.OrderBy(c => c.Number).Select(c => new CriterionView(c.Number, c.Text, c.IsMet, c.Evidence, c.CheckedAt)).ToList(),
            vision.MaxFeatures, vision.Rounds,
            items.Select(w => new VisionFeature(w.Id, w.Ref, w.Title, w.Status, w.VisionCriterion ?? 0)).ToList(), blockers, pauses);
    }
}
