using Fdd.Core.Settings;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;

namespace Fdd.Core.Features.Planning.Commands.SetPriorities;

/// <summary>
/// /plan: stakeholders prioritize analyzed features, with the estimate in front of them. All changes are saved
/// together or not at all. 1 comes first; no priority (null) means not prioritized.
/// </summary>
[RequiresRole(BuiltInRoles.Stakeholder, BuiltInRoles.ProjectOwner, BuiltInRoles.Ceo)]
[AgentStep(SettingKeys.AgentsPlan)]
public sealed record SetPrioritiesCommand(IReadOnlyList<PriorityInput> Priorities) : ICommand<Result>;

public sealed record PriorityInput(Guid WorkItemId, int? Priority);
