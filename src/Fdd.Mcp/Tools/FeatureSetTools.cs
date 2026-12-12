using System.ComponentModel;
using System.Globalization;
using Fdd.Core.Abstractions;
using Fdd.Core.Features.FeatureSets.Commands.CreateFeatureSet;
using Fdd.Core.Features.FeatureSets.Commands.PlaceFeatures;
using Fdd.Core.Features.FeatureSets.Commands.PlanFeatureSet;
using Fdd.Core.Features.FeatureSets.Commands.RemoveFeatureSet;
using Fdd.Core.Features.FeatureSets.Commands.UpdateFeatureSet;
using Fdd.Core.Features.FeatureSets.Queries.GetProgress;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Fdd.Mcp.Tools;

/// <summary>
/// FDD's features list, plan and progress: feature sets grouped in subject areas, a chief programmer and a planned
/// month for each set, and the progress report by milestone (the parking lot).
/// </summary>
[McpServerToolType]
public sealed class FeatureSetTools(IDispatcher dispatcher)
{
    [McpServerTool(Name = "get_progress", Title = "FDD progress report", ReadOnly = true, Idempotent = true)]
    [Description(
        "FDD's progress report. Each feature is as far as the milestones it reached: domain walkthrough (approved) 1%, " +
        "design 40%, design inspection 3%, code 45%, code inspection 10%, promote to build (completed) 1%. Gives the " +
        "project's percentage and the parking lot: subject areas, and in them the feature sets with their percentage, " +
        "chief programmer, planned month and state (Empty, NotStarted, InProgress, Late, Completed). Set details to " +
        "true, or name one set, to also list each feature with its milestones. Like FDD's features list, it holds " +
        "approved features: drafts and features waiting for approval are only counted, as proposed. Not started means " +
        "nothing past the domain walkthrough. Bugs, rejected and cancelled features are left out. The set ids here are " +
        "the ones the other feature set tools take.")]
    public async Task<CallToolResult> GetProgress(
        [Description("Only this feature set, with its features listed.")] Guid? featureSetId = null,
        [Description("List every feature with its milestones, not only the sets.")] bool details = false,
        CancellationToken ct = default) =>
        ToolResults.From(await dispatcher.Query(new GetProgressQuery(featureSetId, details), ct));

    [McpServerTool(Name = "create_feature_set", Title = "Create a feature set")]
    [Description(
        "Creates an FDD feature set: a business activity that groups features, named as an activity, e.g. " +
        "\"Selling a product\" or \"Managing customer accounts\", optionally in a subject area such as \"Sales\". " +
        "Project owners and senior developers. Returns the set's id.")]
    public async Task<CallToolResult> CreateFeatureSet(
        [Description("The set's name, an activity, e.g. 'Selling a product'.")] string name,
        [Description("The subject area it belongs to, e.g. 'Sales'.")] string? subjectArea = null,
        CancellationToken ct = default)
    {
        var created = await dispatcher.Send(new CreateFeatureSetCommand(name, subjectArea), ct);
        return created.IsSuccess ? ToolResults.Ok(new { featureSetId = created.Value }) : ToolResults.Fail(created.Error);
    }

    [McpServerTool(Name = "update_feature_set", Title = "Rename a feature set", Idempotent = true)]
    [Description(
        "Renames a feature set or moves it to another subject area. Leave out what does not change; an empty subject " +
        "area takes the set out of its area. Project owners and senior developers.")]
    public async Task<CallToolResult> UpdateFeatureSet(
        [Description("The set's id, from get_progress.")] Guid featureSetId,
        [Description("The new name.")] string? name = null,
        [Description("The new subject area, or empty for none.")] string? subjectArea = null,
        CancellationToken ct = default) =>
        Done(await dispatcher.Send(new UpdateFeatureSetCommand(featureSetId, name, subjectArea), ct), new { featureSetId, updated = true });

    [McpServerTool(Name = "plan_feature_set", Title = "Plan a feature set", Idempotent = true)]
    [Description(
        "FDD's plan by feature: gives a feature set its chief programmer (a developer or senior developer who leads " +
        "its features through design and build) and the month it should be finished by. Both are replaced; leave one " +
        "out to clear it. The progress report shows a set as Late when its month is over and it is not finished. " +
        "Project owners and senior developers.")]
    public async Task<CallToolResult> PlanFeatureSet(
        [Description("The set's id, from get_progress.")] Guid featureSetId,
        [Description("The chief programmer's person id, from list_people.")] Guid? chiefProgrammerId = null,
        [Description("The planned month, 'yyyy-MM', e.g. '2027-03'.")] string? plannedFinish = null,
        CancellationToken ct = default)
    {
        DateOnly? month = null;
        if (!string.IsNullOrWhiteSpace(plannedFinish))
        {
            if (!DateOnly.TryParseExact(plannedFinish.Trim(), "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
                return ToolResults.Fail(Error.Invalid("The planned month is 'yyyy-MM', e.g. '2027-03'."));
            month = parsed;
        }
        return Done(await dispatcher.Send(new PlanFeatureSetCommand(featureSetId, chiefProgrammerId, month), ct),
            new { featureSetId, chiefProgrammerId, plannedFinish = month?.ToString("yyyy-MM", CultureInfo.InvariantCulture) });
    }

    [McpServerTool(Name = "place_features", Title = "Put features in a feature set", Idempotent = true)]
    [Description(
        "Puts features in a feature set; leave the set out to take them out of any set. All of them or none. Bugs are " +
        "not grouped, and completed, rejected and cancelled features keep their set. Project owners and senior developers.")]
    public async Task<CallToolResult> PlaceFeatures(
        [Description("The features' ids.")] Guid[] workItemIds,
        [Description("The set's id, from get_progress; leave out to take them out of any set.")] Guid? featureSetId = null,
        CancellationToken ct = default) =>
        Done(await dispatcher.Send(new PlaceFeaturesCommand(featureSetId, workItemIds ?? []), ct), new { featureSetId, placed = workItemIds?.Length ?? 0 });

    [McpServerTool(Name = "remove_feature_set", Title = "Remove a feature set", Destructive = true)]
    [Description("Removes an empty feature set. A set that holds features is kept; move them out first with place_features. Project owners and senior developers.")]
    public async Task<CallToolResult> RemoveFeatureSet(
        [Description("The set's id, from get_progress.")] Guid featureSetId,
        CancellationToken ct = default) =>
        Done(await dispatcher.Send(new RemoveFeatureSetCommand(featureSetId), ct), new { featureSetId, removed = true });

    private static CallToolResult Done(Fdd.Core.Abstractions.Result result, object value) => result.IsSuccess ? ToolResults.Ok(value) : ToolResults.Fail(result.Error);
}
