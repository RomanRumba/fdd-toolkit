using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Settings;

namespace Fdd.Core.Features.Review.Commands.ReturnToBuild;

/// <summary>
/// Sends code that passed its review back to build, because it conflicts with the code it must join or fails its tests
/// there. It counts as a review that asked for changes, so agents stop after agents.max-review-rounds.
/// </summary>
[RequiresRole(BuiltInRoles.Developer, BuiltInRoles.SeniorDeveloper)]
[AgentStep(SettingKeys.AgentsBuild)]
public sealed record ReturnToBuildCommand(Guid WorkItemId, string Reason) : ICommand<Result>;
