using Fdd.Core.Abstractions;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.FeatureSets.Commands.PlaceFeatures;

internal sealed class PlaceFeaturesHandler(FddDbContext db, ICurrentUser user) : ICommandHandler<PlaceFeaturesCommand, Result>
{
    public async Task<Result> Handle(PlaceFeaturesCommand command, CancellationToken ct)
    {
        var ids = command.WorkItemIds.Distinct().ToList();
        if (ids.Count == 0)
            return Error.Invalid("Name at least one feature.");
        if (command.FeatureSetId is { } setId
            && !await db.FeatureSets.AnyAsync(s => s.Id == setId && s.ProjectId == user.ProjectId, ct))
            return Error.NotFound($"No feature set {setId} in this project.");

        var items = await db.WorkItems.Where(w => ids.Contains(w.Id) && w.ProjectId == user.ProjectId).ToListAsync(ct);
        if (ids.Except(items.Select(w => w.Id)).FirstOrDefault() is var missing && missing != Guid.Empty)
            return Error.NotFound($"No work item {missing} in this project.");

        foreach (var item in items)
        {
            var placed = item.PlaceInFeatureSet(command.FeatureSetId);
            if (!placed.IsSuccess)
                return placed; // nothing is saved: all or none
        }
        return Result.Ok();
    }
}
