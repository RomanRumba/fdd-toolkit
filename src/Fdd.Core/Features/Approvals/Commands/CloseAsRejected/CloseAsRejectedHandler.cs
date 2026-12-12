using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Approvals.Commands.CloseAsRejected;

internal sealed class CloseAsRejectedHandler(FddDbContext db, ICurrentUser user)
    : ICommandHandler<CloseAsRejectedCommand, Result>
{
    public async Task<Result> Handle(CloseAsRejectedCommand command, CancellationToken ct)
    {
        var feature = await db.WorkItems
            .AsSplitQuery() // one query per collection: rows do not multiply
            .Include(w => w.Approvals)
            .Include(w => w.StatusHistory)
            .SingleOrDefaultAsync(w => w.Id == command.WorkItemId && w.ProjectId == user.ProjectId, ct);
        if (feature is null)
            return Error.NotFound($"No work item {command.WorkItemId} in this project.");

        return feature.CloseAsRejected(user.PersonId, user.HasRole(BuiltInRoles.ProjectOwner), command.Reason);
    }
}
