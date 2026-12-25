using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;

namespace Fdd.Core.Features.Panel.Commands.SetPanelExpert;

/// <summary>Adds an expert of the project's own, or changes its instructions. A setting agents.experts.* puts it at a gate.</summary>
[RequiresRole(BuiltInRoles.Ceo, BuiltInRoles.Sysadmin, BuiltInRoles.DbaAdmin, BuiltInRoles.ProjectOwner)]
[HumanOnly("agents do not change the experts that check their work.")]
public sealed record SetPanelExpertCommand(string Name, string Instructions) : ICommand<Result>;
