using Fdd.Core.Abstractions;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.WorkItems.Commands.SaveDraft;

internal sealed class SaveDraftHandler(FddDbContext db, ICurrentUser user) : ICommandHandler<SaveDraftCommand, Result<int>>
{
    public async Task<Result<int>> Handle(SaveDraftCommand command, CancellationToken ct)
    {
        // Only the newest version is loaded: enough to number the next one and to skip unchanged saves.
        var feature = await db.WorkItems
            .Include(w => w.Documents.OrderByDescending(d => d.Version).Take(1))
            .SingleOrDefaultAsync(w => w.Id == command.WorkItemId && w.ProjectId == user.ProjectId, ct);
        if (feature is null)
            return Error.NotFound($"No work item {command.WorkItemId} in this project.");

        return feature.SaveDraft(user.PersonId, command.Content);
    }
}
