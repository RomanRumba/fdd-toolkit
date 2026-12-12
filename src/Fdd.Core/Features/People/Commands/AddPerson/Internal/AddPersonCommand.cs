using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;

namespace Fdd.Core.Features.People.Commands.AddPerson;

/// <summary>
/// Adds a person to the project with their roles. Someone already known by email (for example from another project
/// on the same server) is linked as they are: the name and notification address given here apply only to someone
/// new. Admins, the CEO and project owners. Returns the person's id.
/// </summary>
[RequiresRole(BuiltInRoles.Sysadmin, BuiltInRoles.DbaAdmin, BuiltInRoles.Ceo, BuiltInRoles.ProjectOwner)]
public sealed record AddPersonCommand(string Name, string Email, IReadOnlyList<string> Roles, string? NotificationAddress)
    : ICommand<Result<Guid>>;
