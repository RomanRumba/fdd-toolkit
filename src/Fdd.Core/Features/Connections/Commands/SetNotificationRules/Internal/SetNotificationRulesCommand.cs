using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;

namespace Fdd.Core.Features.Connections.Commands.SetNotificationRules;

/// <summary>
/// Makes a channel connection the project's notification channel, with the events that send a message and their
/// wording. One channel is active per project, so this replaces any other. Empty rules turn notifications off.
/// </summary>
[RequiresRole(BuiltInRoles.Sysadmin, BuiltInRoles.DbaAdmin, BuiltInRoles.Ceo, BuiltInRoles.ProjectOwner)]
public sealed record SetNotificationRulesCommand(Guid ConnectionId, string? RulesJson) : ICommand<Result>;
