using Fdd.Core.Abstractions;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.WorkItems.Commands.RecordFeatureFile;

internal sealed class RecordFeatureFileHandler(FddDbContext db, ICurrentUser user, TimeProvider clock)
    : ICommandHandler<RecordFeatureFileCommand, Result>
{
    public async Task<Result> Handle(RecordFeatureFileCommand command, CancellationToken ct)
    {
        var item = await db.WorkItems.SingleOrDefaultAsync(w => w.Id == command.WorkItemId && w.ProjectId == user.ProjectId, ct);
        if (item is null)
            return Error.NotFound($"No work item {command.WorkItemId} in this project.");
        return item.RecordFeatureFile(user.PersonId, RecordFeatureFileValidator.Normalize(command.Path), clock.GetUtcNow().UtcDateTime);
    }
}
