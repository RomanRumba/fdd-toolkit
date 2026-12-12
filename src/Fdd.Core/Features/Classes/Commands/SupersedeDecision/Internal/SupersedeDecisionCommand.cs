using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;

namespace Fdd.Core.Features.Classes.Commands.SupersedeDecision;

/// <summary>
/// Replaces a decision with a new one on the same class. A later decision that contradicts an earlier one must
/// supersede it explicitly; a developer decides, never an agent on its own. Returns the new decision's id.
/// </summary>
[RequiresRole(BuiltInRoles.Developer, BuiltInRoles.SeniorDeveloper)]
public sealed record SupersedeDecisionCommand(Guid DecisionId, string Text, string Reason, Guid? WorkItemId) : ICommand<Result<Guid>>;
