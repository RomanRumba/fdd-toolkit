using Fdd.Core.Abstractions;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.WorkItems.Commands.CreateFeature;

internal sealed class CreateFeatureHandler(FddDbContext db, ICurrentUser user)
    : ICommandHandler<CreateFeatureCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(CreateFeatureCommand command, CancellationToken ct)
    {
        if (command.RelatedFeatureId is { } related
            && !await db.WorkItems.AnyAsync(w => w.Id == related && w.ProjectId == user.ProjectId && w.Type == WorkItemType.Feature, ct))
            return Error.NotFound($"No feature {related} in this project.");

        var feature = WorkItem.CreateFeature(user.ProjectId, user.PersonId, command.Title, command.Description, command.RelatedFeatureId);
        db.WorkItems.Add(feature);
        return feature.Id;
    }
}
