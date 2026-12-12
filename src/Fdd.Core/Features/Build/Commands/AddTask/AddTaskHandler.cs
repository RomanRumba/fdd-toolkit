using Fdd.Core.Abstractions;
using Fdd.Core.Persistence;

namespace Fdd.Core.Features.Build.Commands.AddTask;

internal sealed class AddTaskHandler(FddDbContext db, ICurrentUser user, TimeProvider clock) : ICommandHandler<AddTaskCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(AddTaskCommand command, CancellationToken ct)
    {
        var item = await db.LoadWorkItemForBuildAsync(command.WorkItemId, user.ProjectId, ct);
        if (item is null)
            return Error.NotFound($"No work item {command.WorkItemId} in this project.");
        return item.AddTask(user.PersonId, command.Title, clock.GetUtcNow().UtcDateTime);
    }
}
