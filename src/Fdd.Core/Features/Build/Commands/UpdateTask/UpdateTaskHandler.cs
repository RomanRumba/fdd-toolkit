using Fdd.Core.Abstractions;
using Fdd.Core.Persistence;

namespace Fdd.Core.Features.Build.Commands.UpdateTask;

internal sealed class UpdateTaskHandler(FddDbContext db, ICurrentUser user, TimeProvider clock) : ICommandHandler<UpdateTaskCommand, Result>
{
    public async Task<Result> Handle(UpdateTaskCommand command, CancellationToken ct)
    {
        var item = await db.LoadWorkItemForBuildAsync(command.WorkItemId, user.ProjectId, ct);
        if (item is null)
            return Error.NotFound($"No work item {command.WorkItemId} in this project.");
        return item.UpdateTask(user.PersonId, command.TaskId, command.Status, clock.GetUtcNow().UtcDateTime);
    }
}
