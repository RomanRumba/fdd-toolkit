using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;

namespace Fdd.Core.Features.Panel.Commands.RemovePanelExpert;

/// <summary>Removes an expert of the project's own. Refused while a gate uses it. Its verdicts stay.</summary>
[RequiresRole(BuiltInRoles.Ceo, BuiltInRoles.Sysadmin, BuiltInRoles.DbaAdmin, BuiltInRoles.ProjectOwner)]
[HumanOnly("agents do not change the experts that check their work.")]
public sealed record RemovePanelExpertCommand(string Name) : ICommand<Result>;
