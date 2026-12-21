using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.Visions;
using Fdd.Core.Settings;

namespace Fdd.Core.Features.Visions.Commands.RecordVisionCheck;

/// <summary>Records what a check found for each criterion, and ends the round. All met: the vision is achieved.</summary>
[RequiresRole(BuiltInRoles.Stakeholder, BuiltInRoles.ProjectOwner, BuiltInRoles.SeniorDeveloper)]
[AgentStep(SettingKeys.AgentsAddFeature)]
public sealed record RecordVisionCheckCommand(IReadOnlyList<CriterionResult> Results) : ICommand<Result>;
