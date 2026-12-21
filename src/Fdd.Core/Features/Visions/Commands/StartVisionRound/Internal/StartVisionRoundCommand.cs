using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.Visions;
using Fdd.Core.Settings;

namespace Fdd.Core.Features.Visions.Commands.StartVisionRound;

/// <summary>Claims the vision for one round, in which an agent checks the criteria and adds the features that are missing.</summary>
[RequiresRole(BuiltInRoles.Stakeholder, BuiltInRoles.ProjectOwner, BuiltInRoles.SeniorDeveloper)]
[AgentStep(SettingKeys.AgentsAddFeature)]
public sealed record StartVisionRoundCommand : ICommand<Result>;
