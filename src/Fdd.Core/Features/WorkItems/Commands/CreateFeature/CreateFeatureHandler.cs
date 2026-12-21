using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Visions;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Persistence;
using Fdd.Core.Security;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.WorkItems.Commands.CreateFeature;

internal sealed class CreateFeatureHandler(FddDbContext db, ICurrentUser user, AgentGuard guard)
    : ICommandHandler<CreateFeatureCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(CreateFeatureCommand command, CancellationToken ct)
    {
        if (command.RelatedFeatureId is { } related
            && !await db.WorkItems.AnyAsync(w => w.Id == related && w.ProjectId == user.ProjectId && w.Type == WorkItemType.Feature, ct))
            return Error.NotFound($"No feature {related} in this project.");

        var vision = await db.LoadVisionAsync(user.ProjectId, ct) is { Status: VisionStatus.Approved } approved ? approved : null;
        var isAgent = await guard.IsAgentAsync(ct);
        if (command.VisionCriterion is { } number)
        {
            if (vision is null)
                return Error.Conflict("This project has no approved vision, so a feature cannot serve one of its criteria.");
            if (vision.Criteria.All(c => c.Number != number))
                return Error.Invalid($"The vision has no criterion {number}; it has 1 to {vision.Criteria.Count}.");
        }
        else if (vision is not null && isAgent)
        {
            return Error.Invalid("Agents add only features that serve the approved vision: give the number of the criterion (visionCriterion).");
        }
        if (vision is not null && isAgent && await db.WorkItems.CountAsync(w => w.VisionId == vision.Id, ct) >= vision.MaxFeatures)
            return Error.Conflict($"The vision has its most features ({vision.MaxFeatures}). Stop; a human decides whether to allow more.");

        var feature = WorkItem.CreateFeature(user.ProjectId, user.PersonId, command.Title, command.Description, command.RelatedFeatureId);
        if (command.VisionCriterion is { } criterion)
            feature.ServeVision(vision!.Id, criterion);
        db.WorkItems.Add(feature);
        return feature.Id;
    }
}
