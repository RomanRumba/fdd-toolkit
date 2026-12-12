using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Features.WorkItems.Commands.RequestClarification;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.WorkItems.Commands.CancelWorkItem;

internal sealed class CancelWorkItemHandler(FddDbContext db, ICurrentUser user)
    : ICommandHandler<CancelWorkItemCommand, Result<FileToRemove>>
{
    public async Task<Result<FileToRemove>> Handle(CancelWorkItemCommand command, CancellationToken ct)
    {
        var item = await db.WorkItems.SingleOrDefaultAsync(w => w.Id == command.WorkItemId && w.ProjectId == user.ProjectId, ct);
        if (item is null)
            return Error.NotFound($"No work item {command.WorkItemId} in this project.");

        var file = item.FeatureFilePath;
        var cancelled = item.Cancel(user.PersonId, user.HasRole(BuiltInRoles.ProjectOwner), command.Reason);
        if (!cancelled.IsSuccess)
            return cancelled.Error;

        foreach (var decision in await db.ClassDecisions.Where(d => d.WorkItemId == item.Id).ToListAsync(ct))
            decision.Discard();
        foreach (var note in await db.ClassNotes.Where(n => n.WorkItemId == item.Id).ToListAsync(ct))
            note.Discard();
        foreach (var change in await db.SchemaChanges.Where(s => s.WorkItemId == item.Id).ToListAsync(ct))
            change.Discard();

        return new FileToRemove(file);
    }
}
