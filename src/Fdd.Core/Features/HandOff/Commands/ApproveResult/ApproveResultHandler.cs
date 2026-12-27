using Fdd.Core.Abstractions;
using Fdd.Core.Persistence;

namespace Fdd.Core.Features.HandOff.Commands.ApproveResult;

internal sealed class ApproveResultHandler(FddDbContext db, ICurrentUser user, TimeProvider clock) : ICommandHandler<ApproveResultCommand, Result>
{
    public async Task<Result> Handle(ApproveResultCommand command, CancellationToken ct)
    {
        var item = await db.LoadWorkItemForBuildAsync(command.WorkItemId, user.ProjectId, ct);
        if (item is null)
            return Error.NotFound($"No work item {command.WorkItemId} in this project.");
        return item.ApproveResult(user.PersonId, await db.LoadSettingsAsync(user.ProjectId, ct), clock.GetUtcNow().UtcDateTime);
    }
}
