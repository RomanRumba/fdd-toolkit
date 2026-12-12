using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;

namespace Fdd.Core.Features.Connections.Commands.RemoveConnection;

/// <summary>Removes a connection and its credentials. Refused while work items are linked through it.</summary>
[RequiresRole(BuiltInRoles.Sysadmin, BuiltInRoles.DbaAdmin, BuiltInRoles.Ceo, BuiltInRoles.ProjectOwner)]
public sealed record RemoveConnectionCommand(Guid ConnectionId) : ICommand<Result>;
