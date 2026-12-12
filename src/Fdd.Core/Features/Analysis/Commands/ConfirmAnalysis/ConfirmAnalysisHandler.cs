using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Schema;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Analysis.Commands.ConfirmAnalysis;

internal sealed class ConfirmAnalysisHandler(FddDbContext db, ICurrentUser user, TimeProvider clock)
    : ICommandHandler<ConfirmAnalysisCommand, Result>
{
    public async Task<Result> Handle(ConfirmAnalysisCommand command, CancellationToken ct)
    {
        var item = await db.WorkItems.SingleOrDefaultAsync(w => w.Id == command.WorkItemId && w.ProjectId == user.ProjectId, ct);
        if (item is null)
            return Error.NotFound($"No work item {command.WorkItemId} in this project.");

        var confirmed = item.ConfirmAnalysis(user.PersonId, command.TouchesCoreSystem);
        if (!confirmed.IsSuccess)
            return confirmed;

        var now = clock.GetUtcNow().UtcDateTime;
        foreach (var change in await db.SchemaChanges.Where(s => s.WorkItemId == item.Id && s.Status == SchemaChangeStatus.Pending).ToListAsync(ct))
            change.Confirm(user.PersonId, now);
        return Result.Ok();
    }
}
