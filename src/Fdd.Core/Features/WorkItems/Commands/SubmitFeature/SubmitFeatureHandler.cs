using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Visions;
using Fdd.Core.Persistence;
using Fdd.Core.Security;
using Fdd.Core.Settings;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.WorkItems.Commands.SubmitFeature;

internal sealed class SubmitFeatureHandler(FddDbContext db, ICurrentUser user, AgentGuard guard)
    : ICommandHandler<SubmitFeatureCommand, Result>
{
    public async Task<Result> Handle(SubmitFeatureCommand command, CancellationToken ct)
    {
        var feature = await db.WorkItems
            .AsSplitQuery() // one query per collection: rows do not multiply
            .Include(w => w.Approvals)
            .Include(w => w.StatusHistory)
            .SingleOrDefaultAsync(w => w.Id == command.WorkItemId && w.ProjectId == user.ProjectId, ct);
        if (feature is null)
            return Error.NotFound($"No work item {command.WorkItemId} in this project.");

        var unknown = await FindUnknownApprovers(command, ct);
        if (unknown.Count > 0)
            return Error.Invalid($"Not a person or role in this project: {string.Join(", ", unknown)}.");

        var settings = await db.LoadSettingsAsync(user.ProjectId, ct);

        // A human approved the vision, and lets agents approve features: the features agents add for it need no approver.
        var approvedByVision = feature.VisionId is { } visionId && settings.AgentsMay(SettingKeys.AgentsApproveFeature)
            && await guard.IsAgentAsync(ct)
            && await db.Visions.AnyAsync(v => v.Id == visionId && v.Status == VisionStatus.Approved, ct);
        return feature.Submit(user.PersonId, command.Approvers, settings, approvedByVision);
    }

    /// <summary>Named people must hold a role in the project; roles must exist.</summary>
    private async Task<List<string>> FindUnknownApprovers(SubmitFeatureCommand command, CancellationToken ct)
    {
        var personIds = command.Approvers.Where(a => a.PersonId is not null).Select(a => a.PersonId!.Value).Distinct().ToList();
        var roleIds = command.Approvers.Where(a => a.RoleId is not null).Select(a => a.RoleId!.Value).Distinct().ToList();

        var knownPeople = await db.PersonRoles
            .Where(pr => pr.ProjectId == user.ProjectId && personIds.Contains(pr.PersonId))
            .Select(pr => pr.PersonId)
            .Distinct()
            .ToListAsync(ct);
        var knownRoles = await db.Roles
            .Where(r => roleIds.Contains(r.Id))
            .Select(r => r.Id)
            .ToListAsync(ct);

        return personIds.Except(knownPeople).Select(id => $"person {id}")
            .Concat(roleIds.Except(knownRoles).Select(id => $"role {id}"))
            .ToList();
    }
}
