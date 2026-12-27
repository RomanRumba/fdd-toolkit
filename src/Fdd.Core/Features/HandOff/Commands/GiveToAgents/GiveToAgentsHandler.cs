using Fdd.Core.Abstractions;
using Fdd.Core.Persistence;
using Fdd.Core.Security;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.HandOff.Commands.GiveToAgents;

internal sealed class GiveToAgentsHandler(FddDbContext db, ICurrentUser user, TimeProvider clock, AgentGuard guard) : ICommandHandler<GiveToAgentsCommand, Result>
{
    public async Task<Result> Handle(GiveToAgentsCommand command, CancellationToken ct)
    {
        var item = await db.WorkItems.SingleOrDefaultAsync(w => w.Id == command.WorkItemId && w.ProjectId == user.ProjectId, ct);
        if (item is null)
            return Error.NotFound($"No work item {command.WorkItemId} in this project.");
        return item.GiveToAgents(user.PersonId, await guard.AgentIdsAsync(ct), clock.GetUtcNow().UtcDateTime);
    }
}
