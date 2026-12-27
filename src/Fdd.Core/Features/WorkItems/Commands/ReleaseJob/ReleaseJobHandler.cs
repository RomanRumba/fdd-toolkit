using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Persistence;
using Fdd.Core.Security;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.WorkItems.Commands.ReleaseJob;

internal sealed class ReleaseJobHandler(FddDbContext db, ICurrentUser user, TimeProvider clock, AgentGuard guard) : ICommandHandler<ReleaseJobCommand, Result>
{
    public async Task<Result> Handle(ReleaseJobCommand command, CancellationToken ct)
    {
        var item = await db.WorkItems.SingleOrDefaultAsync(w => w.Id == command.WorkItemId && w.ProjectId == user.ProjectId, ct);
        if (item is null)
            return Error.NotFound($"No work item {command.WorkItemId} in this project.");
        var released = item.Release(user.PersonId, user.HasRole(BuiltInRoles.ProjectOwner));
        // A human who gives up a build gives it to anyone, agents too.
        if (released.IsSuccess && item is { Type: WorkItemType.Feature, Status: WorkItemStatus.InBuild, WaitsForHuman: null } && !await guard.IsAgentAsync(ct))
            return item.GiveToAgents(user.PersonId, await guard.AgentIdsAsync(ct), clock.GetUtcNow().UtcDateTime);
        return released;
    }
}
