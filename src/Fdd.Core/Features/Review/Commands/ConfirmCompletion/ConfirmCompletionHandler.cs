using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Schema;
using Fdd.Core.Features.Analysis.Queries.GetAnalysis;
using Fdd.Core.Persistence;
using Fdd.Core.Security;
using Fdd.Core.Settings;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Review.Commands.ConfirmCompletion;

internal sealed class ConfirmCompletionHandler(FddDbContext db, ICurrentUser user, TimeProvider clock, AgentGuard guard)
    : ICommandHandler<ConfirmCompletionCommand, Result<Completion>>
{
    public async Task<Result<Completion>> Handle(ConfirmCompletionCommand command, CancellationToken ct)
    {
        var item = await db.LoadWorkItemForBuildAsync(command.WorkItemId, user.ProjectId, ct);
        // An agent completes what a human approved, or decides it alone when the project lets agents do that.
        if (await guard.CheckAsync(item?.ResultApprovedAt is null ? SettingKeys.AgentsCompleteFeature : null, ct) is { } refused)
            return refused;
        if (item is null)
            return Error.NotFound($"No work item {command.WorkItemId} in this project.");

        // A review finding that matters must not vanish into a completed feature: each is closed first, as fixed
        // (a commit with the ref after the review), dismissed with a reason, or reported as a bug.
        var openFindings = await db.WorkItemComments.AsNoTracking()
            .Where(c => c.WorkItemId == item.Id && c.Source == Domain.WorkItems.CommentSource.Review && !c.IsDismissed
                && (c.Severity == Domain.WorkItems.FindingSeverity.Minor || c.Severity == Domain.WorkItems.FindingSeverity.Major
                    || c.Severity == Domain.WorkItems.FindingSeverity.Critical))
            .OrderBy(c => c.CreatedAt)
            .Select(c => new { c.Id, c.Body })
            .ToListAsync(ct);
        if (openFindings.Count > 0)
            return Error.Conflict(
                "Close the open review findings first: fix one (a commit with the ref) and close it with dismiss_finding " +
                "and fixed: true, or dismiss it with the reason, or report it as a bug and dismiss it naming the bug. Open: " +
                string.Join("; ", openFindings.Select(f => $"{f.Id}: {(f.Body.Length <= 80 ? f.Body : f.Body[..80] + "…")}")) + ".");

        var file = item.FeatureFilePath;
        var settings = await db.LoadSettingsAsync(user.ProjectId, ct);
        var completed = item.Complete(user.PersonId, command.FinalContent ?? "", command.AsBuilt, settings, clock.GetUtcNow().UtcDateTime);
        if (!completed.IsSuccess)
            return completed.Error;

        var activated = await db.ActivateEntriesAsync(item.Id, ct);

        var unapplied = await SchemaChangeReader.Read(db, db.SchemaChanges.Where(s => s.WorkItemId == item.Id
            && (s.Status == SchemaChangeStatus.Pending || s.Status == SchemaChangeStatus.Confirmed)), ct);
        return new Completion(file, activated, unapplied);
    }
}
