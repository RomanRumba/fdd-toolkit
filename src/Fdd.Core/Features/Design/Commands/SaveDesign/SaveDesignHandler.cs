using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Schema;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Design.Commands.SaveDesign;

internal sealed class SaveDesignHandler(FddDbContext db, ICurrentUser user, TimeProvider clock, Security.AgentGuard guard)
    : ICommandHandler<SaveDesignCommand, Result<DesignOutcome>>
{
    public async Task<Result<DesignOutcome>> Handle(SaveDesignCommand command, CancellationToken ct)
    {
        var item = await db.WorkItems
            .AsSplitQuery() // one query per collection: rows do not multiply
            .Include(w => w.Approvals)
            .Include(w => w.Tasks)
            .SingleOrDefaultAsync(w => w.Id == command.WorkItemId && w.ProjectId == user.ProjectId, ct);
        if (item is null)
            return Error.NotFound($"No work item {command.WorkItemId} in this project.");

        if (command.SchemaChanges is { } proposed)
        {
            var classIds = proposed.Where(s => s.ClassId is not null).Select(s => s.ClassId!.Value).Distinct().ToList();
            var known = await db.ClassProfiles.CountAsync(c => c.ProjectId == user.ProjectId && classIds.Contains(c.Id), ct);
            if (known != classIds.Count)
                return Error.Invalid("A schema change names a class that is not in this project. Find ids with search_classes.");
            if (proposed.Any(s => string.IsNullOrWhiteSpace(s.Description)))
                return Error.Invalid("A schema change has no description.");
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var settings = await db.LoadSettingsAsync(user.ProjectId, ct);
        var outcome = item.SaveDesign(user.PersonId, command.Approach ?? "", command.Tasks ?? [], settings, now, await guard.IsAgentAsync(ct));
        if (!outcome.IsSuccess || command.SchemaChanges is not { } changes)
            return outcome;

        // The design's changes replace the analysis's unapplied ones; they were confirmed with the analysis, and the
        // design review (when required) covers the refinement.
        foreach (var earlier in await db.SchemaChanges.Where(s => s.WorkItemId == item.Id).ToListAsync(ct))
            earlier.Discard();
        foreach (var change in changes)
        {
            var schemaChange = new SchemaChange(user.ProjectId, item.Id, change.ClassId, change.Description.Trim(), change.Impact);
            schemaChange.Confirm(user.PersonId, now);
            db.SchemaChanges.Add(schemaChange);
        }
        return outcome;
    }
}
