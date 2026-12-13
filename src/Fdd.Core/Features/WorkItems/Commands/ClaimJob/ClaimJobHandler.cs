using System.Text.RegularExpressions;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Persistence;
using Fdd.Core.Security;
using Fdd.Core.Settings;

namespace Fdd.Core.Features.WorkItems.Commands.ClaimJob;

internal sealed partial class ClaimJobHandler(FddDbContext db, ICurrentUser user, TimeProvider clock, AgentGuard guard)
    : ICommandHandler<ClaimJobCommand, Result<ClaimedJob>>
{

    public async Task<Result<ClaimedJob>> Handle(ClaimJobCommand command, CancellationToken ct)
    {
        var item = await db.LoadWorkItemForChangeAsync(command.WorkItemId, user.ProjectId, ct);
        if (item is null)
            return Error.NotFound($"No work item {command.WorkItemId} in this project.");

        var settings = await db.LoadSettingsAsync(user.ProjectId, ct);
        var job = item.QueuedJob(settings);
        if (command.Job is { } expected && job is not null && !string.Equals(expected.Trim(), job, StringComparison.OrdinalIgnoreCase))
        {
            return Error.Conflict(job == Domain.WorkItems.WorkItem.BuildJob && expected.Trim().Equals(Domain.WorkItems.WorkItem.ReviewJob, StringComparison.OrdinalIgnoreCase)
                ? $"The waiting job is '{job}', not '{expected}': the code is not submitted for review yet, or this project does not require a code review (see get_build). Nothing was claimed."
                : $"The waiting job is '{job}', not '{expected}'. Nothing was claimed.");
        }

        // An agent claims only the jobs the project lets agents do; the job then waits for a human.
        if (job is not null && await guard.CheckAsync(AgentGuard.StepForJob(job), ct) is { } refused)
            return refused;
        if (job == WorkItem.BuildJob && item.IsEscalatedFromAgents(settings) && await guard.IsAgentAsync(ct))
            return Error.Denied(AgentGuard.EscalatedMessage(item.RejectedCodeReviews));

        // The builder reviews their own code (through a fresh agent) only when no other developer could.
        var builderMayReview = job == Domain.WorkItems.WorkItem.ReviewJob && item.SubmittedForReviewById == user.PersonId
            && await db.IsOnlyDeveloperAsync(user.PersonId, user.ProjectId, ct);
        var claimed = item.Claim(user.PersonId, clock.GetUtcNow().UtcDateTime, settings, builderMayReview);
        if (!claimed.IsSuccess)
            return claimed.Error;

        // A bug has no feature file: its report is read with get_bug, so nothing here would be used.
        if (item.Type != Domain.WorkItems.WorkItemType.Feature)
            return new ClaimedJob(item.Id, job!, item.ClaimExpiresAt!.Value, null, false, null, null);

        var document = item.Documents.MaxBy(d => d.Version);
        return new ClaimedJob(
            item.Id,
            Job: job!,
            item.ClaimExpiresAt!.Value,
            item.FeatureFilePath ?? SuggestedPath(item.Title, item.Id),
            FileAlreadyRecorded: item.FeatureFilePath is not null,
            document?.Version,
            // Once the file is recorded it holds the write-up; sending it again only fills the agent's context.
            item.FeatureFilePath is null ? document?.Content : null);
    }

    /// <summary>docs/features/todo/&lt;title-as-slug&gt;-&lt;short id&gt;.md</summary>
    internal static string SuggestedPath(string title, Guid id)
    {
        var slug = NonWord().Replace(title.ToLowerInvariant(), "-").Trim('-');
        if (slug.Length > 50)
            slug = slug[..50].TrimEnd('-');
        var shortId = id.ToString("N")[^8..];
        return $"docs/features/todo/{(slug.Length == 0 ? "feature" : slug)}-{shortId}.md";
    }

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonWord();
}
