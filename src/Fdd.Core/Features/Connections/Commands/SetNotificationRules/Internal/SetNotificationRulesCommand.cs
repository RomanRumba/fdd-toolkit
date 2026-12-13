using Fdd.Core.Settings;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;

namespace Fdd.Core.Features.Connections.Commands.SetNotificationRules;

/// <summary>
/// Makes a channel connection the project's notification channel, with the events that send a message and their
/// wording. One channel is active per project, so this replaces any other. Empty rules turn notifications off.
/// </summary>
[RequiresRole(BuiltInRoles.Sysadmin, BuiltInRoles.DbaAdmin, BuiltInRoles.Ceo, BuiltInRoles.ProjectOwner)]
[HumanOnly("agents do not change settings, people, roles or connections, so they cannot give themselves more rights.")]
public sealed record SetNotificationRulesCommand(Guid ConnectionId, string? RulesJson) : ICommand<Result>;
