using Fdd.Core.Abstractions;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Classes.Commands.RetireClass;

internal sealed class RetireClassHandler(FddDbContext db, ICurrentUser user, TimeProvider clock)
    : ICommandHandler<RetireClassCommand, Result>
{
    public async Task<Result> Handle(RetireClassCommand command, CancellationToken ct)
    {
        var profile = await db.ClassProfiles.SingleOrDefaultAsync(c => c.Id == command.ClassId && c.ProjectId == user.ProjectId, ct);
        if (profile is null)
            return Error.NotFound($"No class {command.ClassId} in this project.");
        return profile.Retire(command.Reason ?? "", clock.GetUtcNow().UtcDateTime);
    }
}
