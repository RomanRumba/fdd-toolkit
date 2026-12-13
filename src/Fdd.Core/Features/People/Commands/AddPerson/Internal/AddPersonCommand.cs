using Fdd.Core.Settings;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;

namespace Fdd.Core.Features.People.Commands.AddPerson;

/// <summary>
/// Adds a person to the project with their roles. Someone already known by email (for example from another project
/// on the same server) is linked as they are: the name and notification address given here apply only to someone
/// new. Admins, the CEO and project owners. Returns the person's id. Agent: an AI agent that works on its own; the
/// project's agent settings limit what it may do. Give it an email of its own, such as builder-1@agents.local.
/// </summary>
[RequiresRole(BuiltInRoles.Sysadmin, BuiltInRoles.DbaAdmin, BuiltInRoles.Ceo, BuiltInRoles.ProjectOwner)]
[HumanOnly("agents do not change settings, people, roles or connections, so they cannot give themselves more rights.")]
public sealed record AddPersonCommand(
    string Name, string Email, IReadOnlyList<string> Roles, string? NotificationAddress, bool Agent = false)
    : ICommand<Result<Guid>>;
