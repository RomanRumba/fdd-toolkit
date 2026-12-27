using Fdd.Core.Abstractions;
using Fdd.Core.Persistence;
using Fdd.Core.Security;

namespace Fdd.Core.Features.Review.Commands.ReturnToBuild;

internal sealed class ReturnToBuildHandler(FddDbContext db, ICurrentUser user, TimeProvider clock, AgentGuard guard) : ICommandHandler<ReturnToBuildCommand, Result>
{
    public async Task<Result> Handle(ReturnToBuildCommand command, CancellationToken ct)
    {
        var item = await db.LoadWorkItemForBuildAsync(command.WorkItemId, user.ProjectId, ct);
        if (item is null)
            return Error.NotFound($"No work item {command.WorkItemId} in this project.");
        var settings = await db.LoadSettingsAsync(user.ProjectId, ct);
        var now = clock.GetUtcNow().UtcDateTime;
        var ofAgents = !item.IsHumansBuild(await guard.AgentIdsAsync(ct));
        var returned = item.ReturnToBuild(user.PersonId, command.Reason, settings, now);
        if (returned.IsSuccess && ofAgents && !await guard.IsAgentAsync(ct))
            item.SentBackByHuman(now);
        return returned;
    }
}
