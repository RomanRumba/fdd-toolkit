using Fdd.Core.Abstractions;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.FeatureSets.Commands.RemoveFeatureSet;

internal sealed class RemoveFeatureSetHandler(FddDbContext db, ICurrentUser user) : ICommandHandler<RemoveFeatureSetCommand, Result>
{
    public async Task<Result> Handle(RemoveFeatureSetCommand command, CancellationToken ct)
    {
        var set = await db.FeatureSets.SingleOrDefaultAsync(s => s.Id == command.FeatureSetId && s.ProjectId == user.ProjectId, ct);
        if (set is null)
            return Error.NotFound($"No feature set {command.FeatureSetId} in this project.");
        var features = await db.WorkItems.CountAsync(w => w.FeatureSetId == set.Id, ct);
        if (features > 0)
            return Error.Conflict($"\"{set.Name}\" still holds {features} feature(s). Move them to another set first (place_features).");
        db.FeatureSets.Remove(set);
        return Result.Ok();
    }
}
