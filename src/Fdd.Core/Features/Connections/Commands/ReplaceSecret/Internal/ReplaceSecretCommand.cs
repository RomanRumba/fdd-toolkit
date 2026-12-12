using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;

namespace Fdd.Core.Features.Connections.Commands.ReplaceSecret;

/// <summary>Replaces a connection's credentials, for example an expired token. CLI only, like adding.</summary>
[RequiresRole(BuiltInRoles.Sysadmin, BuiltInRoles.DbaAdmin, BuiltInRoles.Ceo, BuiltInRoles.ProjectOwner)]
public sealed record ReplaceSecretCommand(string ConnectionName, string? Username, string Secret) : ICommand<Result>;
