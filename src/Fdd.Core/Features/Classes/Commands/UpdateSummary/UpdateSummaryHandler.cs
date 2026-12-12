using Fdd.Core.Abstractions;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Classes.Commands.UpdateSummary;

internal sealed class UpdateSummaryHandler(FddDbContext db, ICurrentUser user) : ICommandHandler<UpdateSummaryCommand, Result>
{
    public async Task<Result> Handle(UpdateSummaryCommand command, CancellationToken ct)
    {
        var profile = await db.ClassProfiles.SingleOrDefaultAsync(c => c.Id == command.ClassId && c.ProjectId == user.ProjectId, ct);
        if (profile is null)
            return Error.NotFound($"No class {command.ClassId} in this project.");
        return profile.UpdateSummary(command.Summary, command.ExpectedVersion);
    }
}
