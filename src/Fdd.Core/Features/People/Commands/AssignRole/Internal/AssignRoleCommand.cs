using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;

namespace Fdd.Core.Features.People.Commands.AssignRole;

/// <summary>Gives a person in the project another role. Admins, the CEO and project owners.</summary>
[RequiresRole(BuiltInRoles.Sysadmin, BuiltInRoles.DbaAdmin, BuiltInRoles.Ceo, BuiltInRoles.ProjectOwner)]
public sealed record AssignRoleCommand(Guid PersonId, string Role) : ICommand<Result>;
