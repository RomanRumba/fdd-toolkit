using Fdd.Core.Abstractions;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.FeatureSets.Commands.CreateFeatureSet;

internal sealed class CreateFeatureSetHandler(FddDbContext db, ICurrentUser user) : ICommandHandler<CreateFeatureSetCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(CreateFeatureSetCommand command, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(command.Name))
            return Error.Invalid("A feature set needs a name, e.g. \"Selling a product\".");
        var name = command.Name.Trim();
        if (name.Length > FeatureSet.NameLength || command.SubjectArea?.Trim().Length > FeatureSet.NameLength)
            return Error.Invalid($"A name is at most {FeatureSet.NameLength} characters.");
        if (await db.FeatureSets.AnyAsync(s => s.ProjectId == user.ProjectId && s.Name == name, ct))
            return Error.Conflict($"There is already a feature set named \"{name}\".");

        var set = new FeatureSet(user.ProjectId, name, command.SubjectArea);
        db.FeatureSets.Add(set);
        return set.Id;
    }
}
