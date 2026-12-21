using Fdd.Core.Settings;
using Fdd.Core.Abstractions;
using Fdd.Core.Features.WorkItems.Commands.RequestClarification;

namespace Fdd.Core.Features.WorkItems.Commands.UpdateFeature;

/// <summary>
/// /update-feature: changes a feature after it was submitted, up to the start of build. All approvals are reset,
/// earlier analysis and design are kept but marked stale, and the feature waits for approval again.
/// Returns the path of the feature file the agent should now delete from the repo, if there is one.
/// </summary>
[AgentStep(SettingKeys.AgentsClarifyFeature)]
[EndsStage]
public sealed record UpdateFeatureCommand(Guid WorkItemId, string Content) : ICommand<Result<FileToRemove>>;
