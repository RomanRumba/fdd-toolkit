using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Classes;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Classes.Commands.AddEntry;

internal sealed class AddEntryHandler(FddDbContext db, ICurrentUser user) : ICommandHandler<AddEntryCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(AddEntryCommand command, CancellationToken ct)
    {
        if (!await db.ClassProfiles.AnyAsync(c => c.Id == command.ClassId && c.ProjectId == user.ProjectId, ct))
            return Error.NotFound($"No class {command.ClassId} in this project.");
        if (command.WorkItemId is { } workItemId && !await db.WorkItems.AnyAsync(w => w.Id == workItemId && w.ProjectId == user.ProjectId, ct))
            return Error.NotFound($"No work item {workItemId} in this project.");

        var text = command.Text.Trim();
        var reason = command.Reason?.Trim();
        ClassEntry entry = command.Kind switch
        {
            EntryKind.Decision => new ClassDecision(command.ClassId, command.WorkItemId, text, reason!, command.Author),
            EntryKind.Note => new ClassNote(command.ClassId, command.WorkItemId, text, reason, command.Author),
            _ => new ClassChange(command.ClassId, command.WorkItemId, text, command.Author),
        };
        if (command.Pinned)
            entry.SetPinned(true);
        db.Add(entry);
        return entry.Id;
    }
}
