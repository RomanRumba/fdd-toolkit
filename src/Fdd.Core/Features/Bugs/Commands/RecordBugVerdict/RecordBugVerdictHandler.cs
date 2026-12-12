using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Bugs.Commands.RecordBugVerdict;

internal sealed class RecordBugVerdictHandler(FddDbContext db, ICurrentUser user, TimeProvider clock) : ICommandHandler<RecordBugVerdictCommand, Result>
{
    public async Task<Result> Handle(RecordBugVerdictCommand command, CancellationToken ct)
    {
        var bug = await db.WorkItems.SingleOrDefaultAsync(w => w.Id == command.WorkItemId && w.ProjectId == user.ProjectId, ct);
        if (bug is null)
            return Error.NotFound($"No work item {command.WorkItemId} in this project.");

        var developer = user.HasRole(BuiltInRoles.Developer) || user.HasRole(BuiltInRoles.SeniorDeveloper);
        var result = bug.BugVerdict(user.PersonId, developer, command.Verdict, command.Notes, clock.GetUtcNow().UtcDateTime);
        if (!result.IsSuccess || command.Verdict != WorkItemStatus.Verified)
            return result;

        foreach (var decision in await db.ClassDecisions.Where(d => d.WorkItemId == bug.Id).ToListAsync(ct))
            decision.Activate();
        foreach (var note in await db.ClassNotes.Where(n => n.WorkItemId == bug.Id).ToListAsync(ct))
            note.Activate();
        return result;
    }
}
