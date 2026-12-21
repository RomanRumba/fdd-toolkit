using Fdd.Core.Abstractions;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.WorkItems.Commands.RecordHandoff;

internal sealed class RecordHandoffHandler(FddDbContext db, ICurrentUser user) : ICommandHandler<RecordHandoffCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(RecordHandoffCommand command, CancellationToken ct)
    {
        var item = await db.WorkItems.SingleOrDefaultAsync(w => w.Id == command.WorkItemId && w.ProjectId == user.ProjectId, ct);
        if (item is null)
            return Error.NotFound($"No work item {command.WorkItemId} in this project.");
        return item.RecordHandoff(user.PersonId, command.Job, command.Text);
    }
}
