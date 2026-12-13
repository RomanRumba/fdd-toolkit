using Fdd.Core.Settings;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;

namespace Fdd.Core.Features.People.Commands.RemoveRole;

/// <summary>
/// Takes a role from a person. Admins, the CEO and project owners. Someone in the project always keeps the ability
/// to manage people, roles and settings, so a project can never lock itself out.
/// </summary>
[RequiresRole(BuiltInRoles.Sysadmin, BuiltInRoles.DbaAdmin, BuiltInRoles.Ceo, BuiltInRoles.ProjectOwner)]
[HumanOnly("agents do not change settings, people, roles or connections, so they cannot give themselves more rights.")]
public sealed record RemoveRoleCommand(Guid PersonId, string Role) : ICommand<Result>;
