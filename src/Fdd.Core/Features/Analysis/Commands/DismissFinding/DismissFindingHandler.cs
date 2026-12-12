using Fdd.Core.Abstractions;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Analysis.Commands.DismissFinding;

internal sealed class DismissFindingHandler(FddDbContext db, ICurrentUser user) : ICommandHandler<DismissFindingCommand, Result>
{
    public async Task<Result> Handle(DismissFindingCommand command, CancellationToken ct)
    {
        var item = await db.WorkItems
            .Include(w => w.Comments.Where(c => c.Id == command.FindingId))
            .SingleOrDefaultAsync(w => w.Id == command.WorkItemId && w.ProjectId == user.ProjectId, ct);
        if (item is null)
            return Error.NotFound($"No work item {command.WorkItemId} in this project.");
        return item.DismissFinding(user.PersonId, command.FindingId, command.Reason, command.Fixed);
    }
}
