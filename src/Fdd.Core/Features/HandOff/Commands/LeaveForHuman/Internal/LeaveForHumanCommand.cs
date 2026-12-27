using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;

namespace Fdd.Core.Features.HandOff.Commands.LeaveForHuman;

/// <summary>
/// An agent leaves the work item for a human: with a question (<paramref name="NeedsAnswer"/>), or because agents cannot do
/// the job. It is a comment too, and the claim ends. No agent takes the item until a human answers or acts.
/// </summary>
[RequiresRole(BuiltInRoles.Developer, BuiltInRoles.SeniorDeveloper)]
public sealed record LeaveForHumanCommand(Guid WorkItemId, string Reason, bool NeedsAnswer) : ICommand<Result>;
