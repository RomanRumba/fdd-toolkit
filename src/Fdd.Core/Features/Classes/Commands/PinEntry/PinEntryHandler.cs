using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Classes;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Classes.Commands.PinEntry;

internal sealed class PinEntryHandler(FddDbContext db, ICurrentUser user) : ICommandHandler<PinEntryCommand, Result>
{
    public async Task<Result> Handle(PinEntryCommand command, CancellationToken ct)
    {
        ClassEntry? entry =
            await db.ClassDecisions.SingleOrDefaultAsync(e => e.Id == command.EntryId, ct) as ClassEntry
            ?? await db.ClassNotes.SingleOrDefaultAsync(e => e.Id == command.EntryId, ct) as ClassEntry
            ?? await db.ClassChanges.SingleOrDefaultAsync(e => e.Id == command.EntryId, ct);
        if (entry is null)
            return Error.NotFound($"No class entry {command.EntryId}.");

        var profile = await db.ClassProfiles.SingleOrDefaultAsync(c => c.Id == entry.ClassProfileId && c.ProjectId == user.ProjectId, ct);
        if (profile is null)
            return Error.NotFound($"No class entry {command.EntryId} in this project.");

        return profile.Pin(entry, command.Pinned, command.ExpectedClassVersion);
    }
}
