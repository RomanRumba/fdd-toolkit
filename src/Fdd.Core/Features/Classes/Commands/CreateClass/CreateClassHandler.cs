using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Classes;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Classes.Commands.CreateClass;

internal sealed class CreateClassHandler(FddDbContext db, ICurrentUser user) : ICommandHandler<CreateClassCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(CreateClassCommand command, CancellationToken ct)
    {
        var name = command.Name.Trim();
        if (await db.ClassProfiles.AnyAsync(c => c.ProjectId == user.ProjectId && c.Name == name, ct))
            return Error.Conflict($"A class named {name} already exists.");

        var profile = ClassProfile.Manual(user.ProjectId, name);
        if (!string.IsNullOrWhiteSpace(command.Summary))
            profile.UpdateSummary(command.Summary, profile.Version);
        db.ClassProfiles.Add(profile);
        return profile.Id;
    }
}
