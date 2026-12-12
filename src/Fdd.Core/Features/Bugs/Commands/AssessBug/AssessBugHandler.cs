using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Schema;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Bugs.Commands.AssessBug;

internal sealed class AssessBugHandler(FddDbContext db, ICurrentUser user, TimeProvider clock) : ICommandHandler<AssessBugCommand, Result<CoreOutcome>>
{
    public async Task<Result<CoreOutcome>> Handle(AssessBugCommand command, CancellationToken ct)
    {
        var bug = await db.WorkItems.Include(w => w.Classes)
            .SingleOrDefaultAsync(w => w.Id == command.WorkItemId && w.ProjectId == user.ProjectId, ct);
        if (bug is null)
            return Error.NotFound($"No work item {command.WorkItemId} in this project.");

        var classIds = command.TouchedClassIds
            .Concat(command.SchemaChanges.Where(s => s.ClassId is not null).Select(s => s.ClassId!.Value))
            .Concat(command.OwnerClassId is { } o ? [o] : [])
            .Distinct().ToList();
        var known = await db.ClassProfiles.CountAsync(c => c.ProjectId == user.ProjectId && classIds.Contains(c.Id), ct);
        if (known != classIds.Count)
            return Error.Invalid("A class is not in this project. Find ids with search_classes.");
        if (command.SchemaChanges.Any(s => string.IsNullOrWhiteSpace(s.Description)))
            return Error.Invalid("A schema change has no description.");

        var now = clock.GetUtcNow().UtcDateTime;
        var settings = await db.LoadSettingsAsync(user.ProjectId, ct);
        var assessed = bug.AssessBug(user.PersonId, command.Cause ?? "", command.Severity, command.OwnerClassId, command.TouchedClassIds,
            command.SchemaChanges.Select(s => s.Impact).ToList(), command.CoreLikelihood, command.CoreReasons ?? "", settings, now);
        if (!assessed.IsSuccess)
            return assessed;

        // A new assessment (after a partial or failed fix) replaces the earlier one's unapplied changes.
        foreach (var earlier in await db.SchemaChanges.Where(s => s.WorkItemId == bug.Id).ToListAsync(ct))
            earlier.Discard();
        foreach (var change in command.SchemaChanges)
        {
            var schemaChange = new SchemaChange(user.ProjectId, bug.Id, change.ClassId, change.Description.Trim(), change.Impact);
            schemaChange.Confirm(user.PersonId, now);
            db.SchemaChanges.Add(schemaChange);
        }
        return assessed;
    }
}
