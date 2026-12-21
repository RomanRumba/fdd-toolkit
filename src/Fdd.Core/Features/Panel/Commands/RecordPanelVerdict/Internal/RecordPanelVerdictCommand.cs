using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.WorkItems;

namespace Fdd.Core.Features.Panel.Commands.RecordPanelVerdict;

/// <summary>
/// One expert of an agent panel gives its verdict on the work at a review gate. The agent must hold the claim of the
/// panel job. The third verdict of a round decides the gate: all clear passes it, problems send the work back to an
/// agent, and a human review stops the agents and tells the human senior developers and project owners. Agents only.
/// </summary>
[RequiresRole(BuiltInRoles.Developer, BuiltInRoles.SeniorDeveloper)]
public sealed record RecordPanelVerdictCommand(Guid WorkItemId, PanelExpert Expert, PanelOutcome Outcome, string Reason)
    : ICommand<Result<PanelResult>>;
