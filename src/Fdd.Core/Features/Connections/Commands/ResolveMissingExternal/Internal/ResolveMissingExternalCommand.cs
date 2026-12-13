using Fdd.Core.Settings;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;

namespace Fdd.Core.Features.Connections.Commands.ResolveMissingExternal;

/// <summary>
/// A person decides about a work item whose external item was deleted: recreate it in the tracker on the next sync,
/// or unlink it and leave it out of that tracker from now on.
/// </summary>
[RequiresRole(BuiltInRoles.Sysadmin, BuiltInRoles.DbaAdmin, BuiltInRoles.Ceo, BuiltInRoles.ProjectOwner)]
[HumanOnly("agents do not change settings, people, roles or connections, so they cannot give themselves more rights.")]
public sealed record ResolveMissingExternalCommand(Guid LinkId, bool Recreate) : ICommand<Result>;
