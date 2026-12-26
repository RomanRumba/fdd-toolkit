using Fdd.Core.Abstractions;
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

        if (command.SchemaChanges is { } proposed && await db.CheckSchemaChangesAsync(proposed, user.ProjectId, ct) is { } invalid)
            return invalid;

        var now = clock.GetUtcNow().UtcDateTime;
        var settings = await db.LoadSettingsAsync(user.ProjectId, ct);
        var outcome = item.SaveDesign(user.PersonId, command.Approach ?? "", command.Tasks ?? [], settings, now, await guard.IsAgentAsync(ct));
        if (!outcome.IsSuccess || command.SchemaChanges is not { } changes)
            return outcome;

        // The design's changes replace the analysis's unapplied ones; they were confirmed with the analysis, and the
        // design review (when required) covers the refinement.
        await db.ReplaceSchemaChangesAsync(item.Id, changes, user.ProjectId, user.PersonId, now, ct);
        return outcome;
    }
}
