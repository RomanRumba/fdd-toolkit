using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Schema;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Persistence;
using Fdd.Core.Security;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Panel.Commands.RecordPanelVerdict;

internal sealed class RecordPanelVerdictHandler(FddDbContext db, ICurrentUser user, TimeProvider clock, AgentGuard guard)
    : ICommandHandler<RecordPanelVerdictCommand, Result<PanelResult>>
{
    public async Task<Result<PanelResult>> Handle(RecordPanelVerdictCommand command, CancellationToken ct)
    {
        if (!await guard.IsAgentAsync(ct))
            return Error.Denied("The panel is three fresh agents. A human decides a gate with its own step: record_decision, confirm_analysis, review_design or record_review_verdict.");

        var item = await db.WorkItems
            .AsSplitQuery()
            .Include(w => w.Approvals)
            .Include(w => w.PanelVerdicts)
            .Include(w => w.Documents.OrderByDescending(d => d.Version).Take(1))
            .SingleOrDefaultAsync(w => w.Id == command.WorkItemId && w.ProjectId == user.ProjectId, ct);
        if (item is null)
            return Error.NotFound($"No work item {command.WorkItemId} in this project.");

        var settings = await db.LoadSettingsAsync(user.ProjectId, ct);
        var agentIds = await guard.AgentIdsAsync(ct);
        if (item.PendingGate(settings, agentIds) is { } gate && await guard.CheckAsync(AgentGuard.StepForGate(gate), ct) is { } refused)
            return refused;

        var now = clock.GetUtcNow().UtcDateTime;
        var result = item.RecordPanelVerdict(user.PersonId, command.Expert, command.Outcome, command.Reason, settings, agentIds, now);
        if (!result.IsSuccess)
            return result.Error;

        // A passed analysis is confirmed with its schema changes, as a human's confirmation would be.
        if (result.Value is { Gate: ReviewGate.Analysis, Step: PanelStep.Passed })
        {
            foreach (var change in await db.SchemaChanges.Where(s => s.WorkItemId == item.Id && s.Status == SchemaChangeStatus.Pending).ToListAsync(ct))
                change.Confirm(user.PersonId, now);
        }
        return result;
    }
}
