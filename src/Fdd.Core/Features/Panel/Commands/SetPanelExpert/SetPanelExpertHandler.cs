using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Projects;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Panel.Commands.SetPanelExpert;

internal sealed class SetPanelExpertHandler(FddDbContext db, ICurrentUser user) : ICommandHandler<SetPanelExpertCommand, Result>
{
    public async Task<Result> Handle(SetPanelExpertCommand command, CancellationToken ct)
    {
        var name = command.Name?.Trim().ToLowerInvariant();
        var existing = await db.ProjectExperts.SingleOrDefaultAsync(e => e.ProjectId == user.ProjectId && e.Name == name, ct);
        if (existing is not null)
            return existing.Change(command.Instructions, user.PersonId);

        var created = ProjectExpert.Create(user.ProjectId, name, command.Instructions, user.PersonId);
        if (!created.IsSuccess)
            return created.Error;
        db.ProjectExperts.Add(created.Value);
        return Result.Ok();
    }
}
