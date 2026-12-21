using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Visions;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Persistence;
using Fdd.Core.Settings;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Visions.Commands.StartVisionRound;

internal sealed class StartVisionRoundHandler(FddDbContext db, ICurrentUser user, TimeProvider clock) : ICommandHandler<StartVisionRoundCommand, Result>
{
    public async Task<Result> Handle(StartVisionRoundCommand command, CancellationToken ct)
    {
        if (await db.LoadVisionAsync(user.ProjectId, ct) is not { } vision)
            return Error.NotFound("This project has no vision. A human writes one with /vision.");
        var settings = await db.LoadSettingsAsync(user.ProjectId, ct);
        return vision.StartRound(user.PersonId, clock.GetUtcNow().UtcDateTime, settings.ClaimDuration);
    }
}
