using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Visions;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Persistence;
using Fdd.Core.Settings;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Visions.Commands.ApproveVision;

internal sealed class ApproveVisionHandler(FddDbContext db, ICurrentUser user, TimeProvider clock) : ICommandHandler<ApproveVisionCommand, Result>
{
    public async Task<Result> Handle(ApproveVisionCommand command, CancellationToken ct)
    {
        if (await db.LoadVisionAsync(user.ProjectId, ct) is not { } vision)
            return Error.NotFound("This project has no vision. A human writes one with /vision.");
        return vision.Approve(user.PersonId, clock.GetUtcNow().UtcDateTime);
    }
}
