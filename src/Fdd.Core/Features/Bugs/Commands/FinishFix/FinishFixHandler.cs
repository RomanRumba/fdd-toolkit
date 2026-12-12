using Fdd.Core.Abstractions;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Bugs.Commands.FinishFix;

internal sealed class FinishFixHandler(FddDbContext db, ICurrentUser user, TimeProvider clock) : ICommandHandler<FinishFixCommand, Result>
{
    public async Task<Result> Handle(FinishFixCommand command, CancellationToken ct)
    {
        var bug = await db.WorkItems.SingleOrDefaultAsync(w => w.Id == command.WorkItemId && w.ProjectId == user.ProjectId, ct);
        if (bug is null)
            return Error.NotFound($"No work item {command.WorkItemId} in this project.");
        return bug.FinishFix(user.PersonId, command.Summary ?? "", clock.GetUtcNow().UtcDateTime);
    }
}
