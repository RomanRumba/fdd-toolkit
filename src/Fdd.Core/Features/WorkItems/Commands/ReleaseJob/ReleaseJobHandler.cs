using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.WorkItems.Commands.ReleaseJob;

internal sealed class ReleaseJobHandler(FddDbContext db, ICurrentUser user) : ICommandHandler<ReleaseJobCommand, Result>
{
    public async Task<Result> Handle(ReleaseJobCommand command, CancellationToken ct)
    {
        var item = await db.WorkItems.SingleOrDefaultAsync(w => w.Id == command.WorkItemId && w.ProjectId == user.ProjectId, ct);
        if (item is null)
            return Error.NotFound($"No work item {command.WorkItemId} in this project.");
        return item.Release(user.PersonId, user.HasRole(BuiltInRoles.ProjectOwner));
    }
}
