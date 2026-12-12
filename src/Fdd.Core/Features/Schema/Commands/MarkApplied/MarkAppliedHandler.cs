using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Schema.Commands.MarkApplied;

internal sealed class MarkAppliedHandler(FddDbContext db, ICurrentUser user, TimeProvider clock) : ICommandHandler<MarkAppliedCommand, Result>
{
    public async Task<Result> Handle(MarkAppliedCommand command, CancellationToken ct)
    {
        var change = await db.SchemaChanges.SingleOrDefaultAsync(s => s.Id == command.SchemaChangeId && s.ProjectId == user.ProjectId, ct);
        if (change is null)
            return Error.NotFound($"No schema change {command.SchemaChangeId} in this project.");

        var settings = await db.LoadSettingsAsync(user.ProjectId, ct);
        return change.MarkApplied(user.PersonId, user.HasRole(BuiltInRoles.DbaAdmin),
            settings.DbaSignOffOnLargeSchemaChanges, clock.GetUtcNow().UtcDateTime);
    }
}
