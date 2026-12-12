using Fdd.Core.Abstractions;
using Fdd.Core.Persistence;
using Fdd.Core.Security;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Connections.Commands.ReplaceSecret;

internal sealed class ReplaceSecretHandler(FddDbContext db, ICurrentUser user, CredentialProtector protector)
    : ICommandHandler<ReplaceSecretCommand, Result>
{
    public async Task<Result> Handle(ReplaceSecretCommand command, CancellationToken ct)
    {
        var connection = await db.ExternalConnections.SingleOrDefaultAsync(c => c.ProjectId == user.ProjectId && c.Name == command.ConnectionName.Trim(), ct);
        if (connection is null)
            return Error.NotFound($"No connection named {command.ConnectionName}.");
        if (string.IsNullOrEmpty(command.Secret))
            return Error.Invalid("The new secret is empty.");
        if (!protector.IsConfigured)
            return Error.Invalid($"No encryption key: set {EnvironmentKeyProvider.Variable} first.");

        connection.ReplaceCredentials(protector.Protect(new Credentials(command.Username?.Trim(), command.Secret)));
        return Result.Ok();
    }
}
