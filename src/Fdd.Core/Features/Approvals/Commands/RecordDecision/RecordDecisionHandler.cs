using Fdd.Core.Abstractions;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Approvals.Commands.RecordDecision;

internal sealed class RecordDecisionHandler(FddDbContext db, ICurrentUser user, TimeProvider clock)
    : ICommandHandler<RecordDecisionCommand, Result>
{
    public async Task<Result> Handle(RecordDecisionCommand command, CancellationToken ct)
    {
        var feature = await db.LoadWorkItemForChangeAsync(command.WorkItemId, user.ProjectId, ct);
        if (feature is null)
            return Error.NotFound($"No work item {command.WorkItemId} in this project.");

        var approver = new Approver(user.PersonId, await db.LoadRoleIdsAsync(user.PersonId, user.ProjectId, ct));
        var settings = await db.LoadSettingsAsync(user.ProjectId, ct);

        return feature.RecordDecision(approver, command.Decision, command.Reason, settings, clock.GetUtcNow().UtcDateTime);
    }
}
