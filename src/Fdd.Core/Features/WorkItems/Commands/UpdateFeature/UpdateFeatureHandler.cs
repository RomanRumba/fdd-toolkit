using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Features.WorkItems.Commands.RequestClarification;
using Fdd.Core.Domain.Schema;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.WorkItems.Commands.UpdateFeature;

internal sealed class UpdateFeatureHandler(FddDbContext db, ICurrentUser user)
    : ICommandHandler<UpdateFeatureCommand, Result<FileToRemove>>
{
    public async Task<Result<FileToRemove>> Handle(UpdateFeatureCommand command, CancellationToken ct)
    {
        var item = await db.LoadWorkItemForChangeAsync(command.WorkItemId, user.ProjectId, ct);
        if (item is null)
            return Error.NotFound($"No work item {command.WorkItemId} in this project.");

        var file = item.FeatureFilePath;
        var result = item.Update(user.PersonId, user.HasRole(BuiltInRoles.Stakeholder), command.Content);
        if (!result.IsSuccess)
            return result.Error;

        // The analysis is stale now: its confirmed schema changes are proposed again until the feature is analyzed again.
        if (item.IsStale)
        {
            foreach (var change in await db.SchemaChanges.Where(s => s.WorkItemId == item.Id && s.Status == SchemaChangeStatus.Confirmed).ToListAsync(ct))
                change.ReturnToPending();
        }
        return new FileToRemove(file);
    }
}
