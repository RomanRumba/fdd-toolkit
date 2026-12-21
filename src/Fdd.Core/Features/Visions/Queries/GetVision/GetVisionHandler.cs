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
        if (settings.ConfirmAnalysisResults)
            pauses.Add($"a human confirms each analysis ({SettingKeys.ConfirmAnalysisResults})");
        if (!settings.AgentsMay(SettingKeys.AgentsConfirmAnalysis))
            pauses.Add($"a human decides when it is not clear if a feature touches the core system ({SettingKeys.AgentsConfirmAnalysis})");
        if (settings.DesignReviewBeforeBuild)
            pauses.Add($"a senior developer reviews each design ({SettingKeys.DesignReviewBeforeBuild})");

        return new VisionView(vision.Id, vision.Ref, vision.Title, vision.Status, vision.Content,
            vision.Criteria.OrderBy(c => c.Number).Select(c => new CriterionView(c.Number, c.Text, c.IsMet, c.Evidence, c.CheckedAt)).ToList(),
            vision.MaxFeatures, vision.Rounds,
            items.Select(w => new VisionFeature(w.Id, w.Ref, w.Title, w.Status, w.VisionCriterion ?? 0)).ToList(), blockers, pauses);
    }
}
