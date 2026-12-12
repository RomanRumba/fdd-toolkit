using Fdd.Core.Abstractions;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Bugs.Commands.AskReporter;

internal sealed class AskReporterHandler(FddDbContext db, ICurrentUser user, TimeProvider clock) : ICommandHandler<AskReporterCommand, Result>
{
    public async Task<Result> Handle(AskReporterCommand command, CancellationToken ct)
    {
        var bug = await db.WorkItems.SingleOrDefaultAsync(w => w.Id == command.WorkItemId && w.ProjectId == user.ProjectId, ct);
        if (bug is null)
            return Error.NotFound($"No work item {command.WorkItemId} in this project.");
        return bug.AskReporter(user.PersonId, command.Question ?? "", clock.GetUtcNow().UtcDateTime);
    }
}
