using Fdd.Core.Abstractions;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Analysis.Commands.SetCoreFlag;

internal sealed class SetCoreFlagHandler(FddDbContext db, ICurrentUser user) : ICommandHandler<SetCoreFlagCommand, Result>
{
    public async Task<Result> Handle(SetCoreFlagCommand command, CancellationToken ct)
    {
        var item = await db.WorkItems.SingleOrDefaultAsync(w => w.Id == command.WorkItemId && w.ProjectId == user.ProjectId, ct);
        if (item is null)
            return Error.NotFound($"No work item {command.WorkItemId} in this project.");
        return item.OverrideCoreFlag(user.PersonId, command.TouchesCoreSystem, command.Reason);
    }
}
