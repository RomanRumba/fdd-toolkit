using System.Text.RegularExpressions;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Persistence;
using Fdd.Core.Security;
using Fdd.Core.Settings;
using Microsoft.EntityFrameworkCore;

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
        var isAgent = await guard.IsAgentAsync(ct);
        var agentIds = isAgent ? await guard.AgentIdsAsync(ct) : new HashSet<Guid>();
        // An agent gets panel jobs at review gates, never one agent's review.
        var job = isAgent ? item.AgentJob(settings, agentIds) : item.QueuedJob(settings);
        if (job is null && isAgent && item.IsWaitingForHumanReview(settings, agentIds))
            return Error.Conflict($"The agent panel sent \"{item.Title}\" to a human review. A human decides it now. Nothing was claimed.");
        if (isAgent && item.WaitsForHuman is not null)
            return Error.Conflict($"Agents left \"{item.Title}\" for a human: {item.WaitsForHumanReason} Nothing was claimed.");
        if (command.Job is { } expected && job is not null && !string.Equals(expected.Trim(), job, StringComparison.OrdinalIgnoreCase))
        {
            return Error.Conflict(job == Domain.WorkItems.WorkItem.BuildJob && expected.Trim().Equals(Domain.WorkItems.WorkItem.ReviewJob, StringComparison.OrdinalIgnoreCase)
                ? $"The waiting job is '{job}', not '{expected}': the code is not submitted for review yet, or this project does not require a code review (see get_build). Nothing was claimed."
                : $"The waiting job is '{job}', not '{expected}'. Nothing was claimed.");
        }

        // An agent claims only the jobs the project lets agents do; the job then waits for a human.
        if (job is not null && await guard.CheckAsync(AgentGuard.StepFor(item, job, settings, agentIds), ct) is { } refused)
            return refused;
        if (job == WorkItem.BuildJob && item.IsEscalatedFromAgents(settings) && isAgent)
            return Error.Denied(AgentGuard.EscalatedMessage(item.RejectedCodeReviews));

        if (isAgent && job is WorkItem.BuildJob or WorkItem.CompleteJob && item.IsHumansBuild(agentIds))
            return Error.Denied($"A human builds \"{item.Title}\". It stays theirs until they give it to agents: /hand-off {item.Ref}. Nothing was claimed.");

        // The builder reviews their own code (through a fresh agent) only when no other developer could.
        var builderMayReview = job == Domain.WorkItems.WorkItem.ReviewJob && item.SubmittedForReviewById == user.PersonId
            && await db.IsOnlyDeveloperAsync(user.PersonId, user.ProjectId, ct);
        var claimed = item.Claim(user.PersonId, clock.GetUtcNow().UtcDateTime, settings, builderMayReview, job);
        if (!claimed.IsSuccess)
            return claimed.Error;

        if (!isAgent)
            item.TakenByHuman();

        var gate = WorkItem.IsPanelJob(job) ? item.PendingGate(settings, agentIds) : null;
        var handoffs = await Handoffs(item.Id, forPanel: gate is not null, ct);

        // A bug has no feature file: its report is read with get_bug, so nothing here would be used.
        if (item.Type != Domain.WorkItems.WorkItemType.Feature)
            return new ClaimedJob(item.Id, job!, item.ClaimExpiresAt!.Value, null, false, null, null, gate, handoffs);

        var document = item.Documents.MaxBy(d => d.Version);
        return new ClaimedJob(
            item.Id,
            Job: job!,
            item.ClaimExpiresAt!.Value,
            item.FeatureFilePath ?? SuggestedPath(item.Title, item.Id),
            FileAlreadyRecorded: item.FeatureFilePath is not null,
            document?.Version,
            // Once the file is recorded it holds the write-up; sending it again only fills the agent's context.
            item.FeatureFilePath is null ? document?.Content : null,
            gate,
            handoffs,
            gate is null ? null : await Gates(item, agentIds, ct),
            gate is null ? null : await ExpertInstructions(WorkItem.ExpertOfJob(job)!, ct),
            gate == ReviewGate.Code ? await Documents.ApprovalChanges.SinceApproval(db, item.Id, ct) : null);
    }

    private async Task<string?> ExpertInstructions(string expert, CancellationToken ct) =>
        PanelExperts.BuiltIn.Contains(expert) ? null
            : await db.ProjectExperts.AsNoTracking().Where(e => e.ProjectId == user.ProjectId && e.Name == expert)
                .Select(e => e.Instructions).SingleOrDefaultAsync(ct);

    /// <summary>
    /// The recorded decision at each gate, for a panel expert. The latest request at a gate counts, so a design that was
    /// done again after its review is waiting, not passed. Agents decide only as a panel.
    /// </summary>
    private async Task<IReadOnlyList<GateDecision>> Gates(WorkItem item, IReadOnlySet<Guid> agentIds, CancellationToken ct)
    {
        GateDecision Approval(ReviewGate gate, ApprovalStage stage)
        {
            var requests = item.Approvals.Where(a => a.Stage == stage).ToList();
            var latest = stage == ApprovalStage.Feature
                ? requests.Where(a => a.Round == item.ApprovalRound).ToList()
                : requests.OrderByDescending(a => a.CreatedAt).Take(1).ToList();
            if (latest.Count == 0)
                return new GateDecision(gate, GateState.NoDecisionRecorded, null);
            var rejected = latest.FirstOrDefault(a => a.Decision == ApprovalDecision.Rejected);
            if (rejected is null && latest.Any(a => a.Decision == ApprovalDecision.Pending))
                return new GateDecision(gate, GateState.Waiting, null);
            var decided = rejected ?? latest[0];
            return new GateDecision(gate, rejected is null ? GateState.Passed : GateState.ProblemsFound,
                decided.DecidedById is { } by && agentIds.Contains(by) ? "panel" : "human");
        }

        // A human's confirmation of an analysis leaves no record of its own; a panel's round does.
        async Task<GateDecision> Analysis()
        {
            if (item.AnalysisAwaitingConfirmation)
                return new GateDecision(ReviewGate.Analysis, GateState.Waiting, null);
            var round = await db.PanelVerdicts.AsNoTracking()
                .Where(v => v.WorkItemId == item.Id && v.Gate == ReviewGate.Analysis)
                .ToListAsync(ct);
            round.RemoveAll(v => v.Round != round.Max(r => r.Round));
            var passed = round.Count > 0 && round.Count == round[0].RoundSize
                && round.All(v => v.Outcome == PanelOutcome.Clear && v.CreatedAt >= item.AnalyzedAt);
            return passed
                ? new GateDecision(ReviewGate.Analysis, GateState.Passed, "panel")
                : new GateDecision(ReviewGate.Analysis, GateState.NoDecisionRecorded, null);
        }

        return
        [
            Approval(ReviewGate.Feature, ApprovalStage.Feature),
            await Analysis(),
            Approval(ReviewGate.Design, ApprovalStage.DesignReview),
            Approval(ReviewGate.Code, ApprovalStage.CodeReview),
        ];
    }

    private const int MaxHandoffs = 8;

    /// <summary>
    /// What the earlier stages left for this one, oldest first: the newest few. A panel expert does not get what other
    /// experts wrote, because each one decides alone.
    /// </summary>
    private async Task<IReadOnlyList<Handoff>> Handoffs(Guid workItemId, bool forPanel, CancellationToken ct)
    {
        var newest = await (
                from c in db.WorkItemComments.AsNoTracking()
                join p in db.People.AsNoTracking() on c.AuthorId equals p.Id into authors
                from p in authors.DefaultIfEmpty()
                where c.WorkItemId == workItemId && c.Source == CommentSource.Handoff
                    && (!forPanel || c.Stage == null || !c.Stage.StartsWith(WorkItem.PanelJobPrefix))
                orderby c.CreatedAt descending
                select new Handoff(c.Stage ?? "", p == null ? null : p.Name, c.CreatedAt, c.Body))
            .Take(MaxHandoffs)
            .ToListAsync(ct);
        newest.Reverse();
        return newest;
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
