using Fdd.Core.Abstractions;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.FeatureSets.Commands.UpdateFeatureSet;

internal sealed class UpdateFeatureSetHandler(FddDbContext db, ICurrentUser user) : ICommandHandler<UpdateFeatureSetCommand, Result>
{
    public async Task<Result> Handle(UpdateFeatureSetCommand command, CancellationToken ct)
    {
        var set = await db.FeatureSets.SingleOrDefaultAsync(s => s.Id == command.FeatureSetId && s.ProjectId == user.ProjectId, ct);
        if (set is null)
            return Error.NotFound($"No feature set {command.FeatureSetId} in this project.");
        if (command.Name?.Trim().Length > FeatureSet.NameLength || command.SubjectArea?.Trim().Length > FeatureSet.NameLength)
            return Error.Invalid($"A name is at most {FeatureSet.NameLength} characters.");

        if (!string.IsNullOrWhiteSpace(command.Name))
        {
            var name = command.Name.Trim();
            if (await db.FeatureSets.AnyAsync(s => s.ProjectId == user.ProjectId && s.Name == name && s.Id != set.Id, ct))
                return Error.Conflict($"There is already a feature set named \"{name}\".");
        }
        set.Rename(command.Name ?? "", command.SubjectArea);
        return Result.Ok();
    }
}
