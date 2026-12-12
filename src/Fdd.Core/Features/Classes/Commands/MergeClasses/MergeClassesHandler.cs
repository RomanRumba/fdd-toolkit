using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Classes;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Classes.Commands.MergeClasses;

internal sealed class MergeClassesHandler(FddDbContext db, ICurrentUser user)
    : ICommandHandler<MergeClassesCommand, Result<MergedClasses>>
{
    public async Task<Result<MergedClasses>> Handle(MergeClassesCommand command, CancellationToken ct)
    {
        var classes = await db.ClassProfiles
            .Where(c => c.ProjectId == user.ProjectId && (c.Id == command.FromClassId || c.Id == command.IntoClassId))
            .ToListAsync(ct);
        var from = classes.SingleOrDefault(c => c.Id == command.FromClassId);
        var into = classes.SingleOrDefault(c => c.Id == command.IntoClassId);
        if (from is null)
            return Error.NotFound($"No class {command.FromClassId} in this project.");
        if (into is null)
            return Error.NotFound($"No class {command.IntoClassId} in this project.");

        var merged = from.MergeInto(into);
        if (!merged.IsSuccess)
            return merged.Error;

        // The knowledge moves; each entry keeps its own author, status and pin.
        var entries = new List<ClassEntry>();
        entries.AddRange(await db.ClassDecisions.Where(e => e.ClassProfileId == from.Id).ToListAsync(ct));
        entries.AddRange(await db.ClassNotes.Where(e => e.ClassProfileId == from.Id).ToListAsync(ct));
        entries.AddRange(await db.ClassChanges.Where(e => e.ClassProfileId == from.Id).ToListAsync(ct));
        entries.ForEach(e => e.MoveTo(into.Id));
        db.Add(new ClassChange(into.Id, null, $"Merged class {from.Name} into {into.Name}: {command.Reason.Trim()}", EntryAuthor.Developer));

        // Its relationships came from the diagram; the next import draws them for the class that remains.
        db.ClassRelationships.RemoveRange(await db.ClassRelationships
            .Where(r => r.FromClassId == from.Id || r.ToClassId == from.Id)
            .ToListAsync(ct));

        var workItems = await db.WorkItems
            .Include(w => w.Classes)
            .Where(w => w.ProjectId == user.ProjectId
                && (w.OwnerClassId == from.Id || w.Classes.Any(c => c.ClassProfileId == from.Id)))
            .ToListAsync(ct);
        var updated = workItems.Count(w => w.ReplaceClass(from.Id, into.Id));

        return new MergedClasses(from.Name, into.Name, entries.Count, updated);
    }
}
