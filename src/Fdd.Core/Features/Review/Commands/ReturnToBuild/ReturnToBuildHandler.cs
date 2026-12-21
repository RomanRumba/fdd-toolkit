using Fdd.Core.Abstractions;
using Fdd.Core.Persistence;

namespace Fdd.Core.Features.Review.Commands.ReturnToBuild;

internal sealed class ReturnToBuildHandler(FddDbContext db, ICurrentUser user, TimeProvider clock) : ICommandHandler<ReturnToBuildCommand, Result>
{
    public async Task<Result> Handle(ReturnToBuildCommand command, CancellationToken ct)
    {
        var item = await db.LoadWorkItemForBuildAsync(command.WorkItemId, user.ProjectId, ct);
        if (item is null)
            return Error.NotFound($"No work item {command.WorkItemId} in this project.");
        var settings = await db.LoadSettingsAsync(user.ProjectId, ct);
        return item.ReturnToBuild(user.PersonId, command.Reason, settings, clock.GetUtcNow().UtcDateTime);
    }
}
