using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Visions;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Persistence;
using Fdd.Core.Settings;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Visions.Commands.SaveVision;

internal sealed class SaveVisionHandler(FddDbContext db, ICurrentUser user) : ICommandHandler<SaveVisionCommand, Result>
{
    public async Task<Result> Handle(SaveVisionCommand command, CancellationToken ct)
    {
        var vision = await db.LoadVisionAsync(user.ProjectId, ct);
        if (vision is null or { Status: VisionStatus.Achieved })
        {
            vision = new Vision(user.ProjectId, user.PersonId);
            db.Visions.Add(vision);
        }
        return vision.Save(command.Title, command.Content, command.Criteria, command.MaxFeatures ?? vision.MaxFeatures);
    }
}
