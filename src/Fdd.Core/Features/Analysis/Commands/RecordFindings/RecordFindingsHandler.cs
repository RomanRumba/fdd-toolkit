using Fdd.Core.Abstractions;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Analysis.Commands.RecordFindings;

internal sealed class RecordFindingsHandler(FddDbContext db, ICurrentUser user)
    : ICommandHandler<RecordFindingsCommand, Result<IReadOnlyList<Guid>>>
{
    public async Task<Result<IReadOnlyList<Guid>>> Handle(RecordFindingsCommand command, CancellationToken ct)
    {
        var item = await db.WorkItems.SingleOrDefaultAsync(w => w.Id == command.WorkItemId && w.ProjectId == user.ProjectId, ct);
        if (item is null)
            return Error.NotFound($"No work item {command.WorkItemId} in this project.");
        return item.RecordFindings(user.PersonId, command.Source, command.Findings);
    }
}
