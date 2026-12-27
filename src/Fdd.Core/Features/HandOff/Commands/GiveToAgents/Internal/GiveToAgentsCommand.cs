using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;

namespace Fdd.Core.Features.HandOff.Commands.GiveToAgents;

/// <summary>
/// A human gives an approved feature to agents, also a build of their own. A hand-off takes it next, also one that runs already.
/// </summary>
[RequiresRole(BuiltInRoles.Developer, BuiltInRoles.SeniorDeveloper, BuiltInRoles.ProjectOwner)]
[HumanOnly("a build stays with the human who started it until a human gives it away.")]
public sealed record GiveToAgentsCommand(Guid WorkItemId) : ICommand<Result>;
