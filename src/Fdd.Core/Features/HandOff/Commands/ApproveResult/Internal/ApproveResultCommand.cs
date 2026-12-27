using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;

namespace Fdd.Core.Features.HandOff.Commands.ApproveResult;

/// <summary>
/// A human approves what agents built, after its code review passed. An agent then completes the feature and the hand-off
/// merges it, also when agents.complete-feature is off.
/// </summary>
[RequiresRole(BuiltInRoles.Developer, BuiltInRoles.SeniorDeveloper)]
[HumanOnly("the human decides here that the feature is good enough for the main branch.")]
public sealed record ApproveResultCommand(Guid WorkItemId) : ICommand<Result>;
