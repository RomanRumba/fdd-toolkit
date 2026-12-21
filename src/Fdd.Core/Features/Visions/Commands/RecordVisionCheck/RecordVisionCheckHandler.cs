using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Visions;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Persistence;
using Fdd.Core.Settings;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Visions.Commands.RecordVisionCheck;

internal sealed class RecordVisionCheckHandler(FddDbContext db, ICurrentUser user, TimeProvider clock) : ICommandHandler<RecordVisionCheckCommand, Result>
{
    public async Task<Result> Handle(RecordVisionCheckCommand command, CancellationToken ct)
    {
        if (await db.LoadVisionAsync(user.ProjectId, ct) is not { } vision)
            return Error.NotFound("This project has no vision. A human writes one with /vision.");
        var open = await db.WorkItems.CountAsync(w => w.VisionId == vision.Id && w.Status != WorkItemStatus.Completed
            && w.Status != WorkItemStatus.Cancelled && w.Status != WorkItemStatus.Rejected, ct);
        return vision.RecordCheck(user.PersonId, command.Results, open, clock.GetUtcNow().UtcDateTime);
    }
}
