using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Integrations;
using Fdd.Core.Persistence;
using Fdd.Core.Security;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Connections.Commands.AddConnection;

internal sealed class AddConnectionHandler(FddDbContext db, ICurrentUser user, CredentialProtector protector)
    : ICommandHandler<AddConnectionCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(AddConnectionCommand command, CancellationToken ct)
    {
        var name = command.Name.Trim();
        if (await db.ExternalConnections.AnyAsync(c => c.ProjectId == user.ProjectId && c.Name == name, ct))
            return Error.Conflict($"A connection named {name} already exists.");
        // A connection without credentials (e.g. an attachments folder) stores nothing secret, so it needs no key.
        if (command.AuthType != ConnectionAuthType.None && !protector.IsConfigured)
            return Error.Invalid($"No encryption key: set {EnvironmentKeyProvider.Variable} first (`fdd key` creates one).");

        var encrypted = command.AuthType == ConnectionAuthType.None
            ? ""
            : protector.Protect(new Credentials(command.Username?.Trim(), command.Secret!));
        var connection = new ExternalConnection(user.ProjectId, name, command.ServiceType, command.BaseUrl.TrimEnd('/'), command.AuthType, encrypted);
        db.ExternalConnections.Add(connection);
        return connection.Id;
    }
}
