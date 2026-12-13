using Fdd.Core.Settings;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Integrations;
using Fdd.Core.Domain.People;

namespace Fdd.Core.Features.Connections.Commands.AddConnection;

/// <summary>
/// Adds a connection to an external service, with its credentials encrypted. Offered only by the CLI, which reads
/// the secret from a hidden prompt, so a secret never passes through the AI agent. Returns the connection id.
/// </summary>
[RequiresRole(BuiltInRoles.Sysadmin, BuiltInRoles.DbaAdmin, BuiltInRoles.Ceo, BuiltInRoles.ProjectOwner)]
[HumanOnly("agents do not change settings, people, roles or connections, so they cannot give themselves more rights.")]
public sealed record AddConnectionCommand(
    string Name,
    string ServiceType,
    string BaseUrl,
    ConnectionAuthType AuthType,
    string? Username,
    string? Secret) : ICommand<Result<Guid>>;
