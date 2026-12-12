using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;

namespace Fdd.Core.Features.Analysis.Commands.DismissFinding;

/// <summary>A developer closes a finding: dismissed (not acted on), or fixed, with the reason or what was changed.</summary>
[RequiresRole(BuiltInRoles.Developer, BuiltInRoles.SeniorDeveloper)]
public sealed record DismissFindingCommand(Guid WorkItemId, Guid FindingId, string Reason, bool Fixed = false) : ICommand<Result>;
