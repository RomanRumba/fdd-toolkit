using Fdd.Core.Settings;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;

namespace Fdd.Core.Features.Connections.Commands.SetSyncMapping;

/// <summary>
/// Sets how work items map to an issue tracker's items (see <see cref="Integrations.SyncMapping"/>), or turns sync
/// off with an empty mapping. The server follows it when priorities and statuses change.
/// </summary>
[RequiresRole(BuiltInRoles.Sysadmin, BuiltInRoles.DbaAdmin, BuiltInRoles.Ceo, BuiltInRoles.ProjectOwner)]
[HumanOnly("agents do not change settings, people, roles or connections, so they cannot give themselves more rights.")]
public sealed record SetSyncMappingCommand(Guid ConnectionId, string? MappingJson) : ICommand<Result>;
