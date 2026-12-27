using Fdd.Core.Abstractions;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Persistence;
using Fdd.Core.Security;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.HandOff.Commands.LeaveForHuman;

internal sealed class LeaveForHumanHandler(FddDbContext db, ICurrentUser user, TimeProvider clock, AgentGuard guard) : ICommandHandler<LeaveForHumanCommand, Result>
{
    public async Task<Result> Handle(LeaveForHumanCommand command, CancellationToken ct)
    {
        if (!await guard.IsAgentAsync(ct))
            return Error.Denied("Only an agent leaves work for a human. A person claims the job, or writes a comment.");
        var item = await db.WorkItems.SingleOrDefaultAsync(w => w.Id == command.WorkItemId && w.ProjectId == user.ProjectId, ct);
        if (item is null)
            return Error.NotFound($"No work item {command.WorkItemId} in this project.");
        return item.LeaveForHuman(user.PersonId, command.NeedsAnswer ? HumanNeed.Answer : HumanNeed.Look, command.Reason, clock.GetUtcNow().UtcDateTime);
    }
}
