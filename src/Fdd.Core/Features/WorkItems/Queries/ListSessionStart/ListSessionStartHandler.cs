using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.Analysis;
using Fdd.Core.Persistence;
using Fdd.Core.Settings;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.WorkItems.Queries.ListSessionStart;

internal sealed class ListSessionStartHandler(FddDbContext db, ICurrentUser user, TimeProvider clock)
    : IQueryHandler<ListSessionStartQuery, SessionStart>
{
    private const int MaxPerList = 20;

    public async Task<SessionStart> Handle(ListSessionStartQuery query, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var me = user.PersonId;
        var project = user.ProjectId;

        var name = await db.People.AsNoTracking().Where(p => p.Id == me).Select(p => p.Name).SingleOrDefaultAsync(ct) ?? "unknown";
        var myRoles = await (
                from pr in db.PersonRoles.AsNoTracking()
                join r in db.Roles.AsNoTracking() on pr.RoleId equals r.Id
                where pr.PersonId == me && pr.ProjectId == project
                select new { r.Id, r.Name })
            .ToListAsync(ct);
        var myRoleIds = myRoles.Select(r => r.Id).ToList();
        var roleNames = await db.Roles.AsNoTracking().ToDictionaryAsync(r => r.Id, r => r.Name, ct);

        var items = db.WorkItems.AsNoTracking().Where(w => w.ProjectId == project);

        // Approval requests in the current round that I can answer and have not answered yet.
        var openRequests = await (
                from w in items
                where w.Status == WorkItemStatus.WaitingForApproval && w.AuthorId != me
                from a in w.Approvals
                where a.Stage == ApprovalStage.Feature && a.Round == w.ApprovalRound && a.Decision == ApprovalDecision.Pending
                    && (a.ApproverPersonId == me || (a.ApproverRoleId != null && myRoleIds.Contains(a.ApproverRoleId.Value)))
                    && !w.Approvals.Any(d => d.Round == w.ApprovalRound && d.Stage == ApprovalStage.Feature && d.DecidedById == me)
                orderby w.CreatedAt
                select new { w.Id, w.Title, a.ApproverRoleId })
            .ToListAsync(ct);
        var approvals = openRequests
            .GroupBy(r => (r.Id, r.Title))
            .Select(g => new WaitingItem(g.Key.Id, g.Key.Title,
                g.All(r => r.ApproverRoleId is not null) ? $"as {roleNames[g.First().ApproverRoleId!.Value]}" : null))
            .Take(MaxPerList)
            .ToList();
        // A request in a later round says what changed, so the approver knows it is not new and reads the changes.
        var changes = await Documents.ApprovalChanges.For(db, approvals.Select(a => a.Id).ToList(), ct);
        approvals = approvals
            .Select(a => changes.TryGetValue(a.Id, out var c)
                ? a with { Note = string.Join("; ", new[] { a.Note, Documents.TextDiff.Describe(c) }.Where(n => n is not null)) }
                : a)
            .ToList();

        var clarifications = await items
            .Where(w => w.AuthorId == me && w.Status == WorkItemStatus.NeedsClarification)
            .OrderBy(w => w.CreatedAt)
            .Select(w => new WaitingItem(w.Id, w.Title,
                w.Comments.OrderByDescending(c => c.CreatedAt).Select(c => c.Body).FirstOrDefault()))
            .Take(MaxPerList)
            .ToListAsync(ct);

        var blocked = await items
            .Where(w => w.AuthorId == me && w.Status == WorkItemStatus.WaitingForApproval
                && w.Approvals.Any(a => a.Round == w.ApprovalRound && a.Stage == ApprovalStage.Feature && a.Decision == ApprovalDecision.Rejected))
            .OrderBy(w => w.CreatedAt)
            .Select(w => new WaitingItem(w.Id, w.Title, "a rejection is blocking it"))
            .Take(MaxPerList)
            .ToListAsync(ct);

        var drafts = await items
            .Where(w => w.AuthorId == me && w.Status == WorkItemStatus.Draft)
            .OrderBy(w => w.CreatedAt)
            .Select(w => new WaitingItem(w.Id, w.Title, null))
            .Take(MaxPerList)
            .ToListAsync(ct);

        var isDeveloper = myRoles.Any(r => r.Name is BuiltInRoles.Developer or BuiltInRoles.SeniorDeveloper);
        var waitingForAnalysis = !isDeveloper ? [] : await items
            .Where(w => w.Type == WorkItemType.Feature && w.Status == WorkItemStatus.Accepted && !w.AnalysisAwaitingConfirmation
                && (w.ClaimedById == null || w.ClaimExpiresAt <= now))
            .OrderBy(w => w.Priority == null).ThenBy(w => w.Priority).ThenBy(w => w.CreatedAt)
            .Select(w => new WaitingItem(w.Id, w.Title, w.IsStale ? "stale: updated since its last analysis" : null))
            .Take(MaxPerList)
            .ToListAsync(ct);

        var toConfirm = !isDeveloper ? [] : await items
            .Where(w => w.AnalysisAwaitingConfirmation)
            .OrderBy(w => w.AnalyzedAt)
            .Select(w => new WaitingItem(w.Id, w.Title, w.CoreNeedsConfirmation ? "also decide whether it touches the core system" : null))
            .Take(MaxPerList)
            .ToListAsync(ct);

        // Open findings from /criticize made since the latest analysis; older ones were answered by analyzing again.
        var findings = !isDeveloper ? [] : (await items
                .Where(w => w.AnalyzedAt != null && !WorkItemTransitions.FinishedStatuses.Contains(w.Status))
                .Select(w => new
                {
                    w.Id,
                    w.Title,
                    Open = w.Comments.Count(c => c.Source == CommentSource.Criticize && !c.IsDismissed && c.CreatedAt >= w.AnalyzedAt),
                })
                .Where(w => w.Open > 0)
                .OrderByDescending(w => w.Open).ThenBy(w => w.Id) // most to answer first, the same every time
                .Take(MaxPerList)
                .ToListAsync(ct))
            .Select(w => new WaitingItem(w.Id, w.Title, $"{w.Open} open finding(s) on the analysis"))
            .ToList();

        var settings = await db.LoadSettingsAsync(project, ct);
        // Approved features in no feature set: project owners and senior developers place them (/features-list), so the
        // progress report shows each in its subject area.
        var canPlace = myRoles.Any(r => r.Name is BuiltInRoles.ProjectOwner or BuiltInRoles.SeniorDeveloper);
        var withoutSet = !canPlace ? [] : await items
            .Where(w => w.Type == WorkItemType.Feature && w.FeatureSetId == null
                && (w.Status == WorkItemStatus.Accepted || w.Status == WorkItemStatus.Analyzed
                    || w.Status == WorkItemStatus.InDesign || w.Status == WorkItemStatus.InBuild || w.Status == WorkItemStatus.InReview))
            .OrderBy(w => w.CreatedAt)
            .Select(w => new WaitingItem(w.Id, w.Title, "in no feature set: place it with /features-list"))
            .Take(MaxPerList)
            .ToListAsync(ct);

        // Design: analyzed features nobody is designing (highest priority first), designs waiting for a senior developer, and my designs sent back.
        var readyForDesign = !isDeveloper ? [] : await items
            .Where(w => w.Type == WorkItemType.Feature && w.Status == WorkItemStatus.Analyzed && !w.AnalysisAwaitingConfirmation
                && (w.ClaimedById == null || w.ClaimExpiresAt <= now))
            .OrderBy(w => w.Priority == null).ThenBy(w => w.Priority).ThenBy(w => w.AnalyzedAt)
            .Select(w => new WaitingItem(w.Id, w.Title, w.Priority == null ? null : "priority " + w.Priority))
            .Take(MaxPerList)
            .ToListAsync(ct);

        var isSenior = myRoles.Any(r => r.Name == BuiltInRoles.SeniorDeveloper);
        var designReviews = !isSenior ? [] : await items
            .Where(w => w.Status == WorkItemStatus.InDesign && w.DesignedAt != null
                && w.DesignedById != me
                && w.Approvals.Any(a => a.Stage == ApprovalStage.DesignReview && a.Decision == ApprovalDecision.Pending && a.CreatedAt >= w.DesignedAt))
            .OrderBy(w => w.DesignedAt)
            .Select(w => new WaitingItem(w.Id, w.Title, w.TouchesCoreSystem ? "touches the core system" : null))
            .Take(MaxPerList)
            .ToListAsync(ct);

        // Two plain queries; picking the latest review per design in SQL would need APPLY, which SQLite lacks.
        var myDesigns = await items
            .Where(w => w.Status == WorkItemStatus.InDesign && w.DesignedById == me)
            .Select(w => new { w.Id, w.Title, w.DesignedAt })
            .ToListAsync(ct);
        var myDesignIds = myDesigns.Select(d => d.Id).ToList();
        var reviews = await db.WorkItemApprovals.AsNoTracking()
            .Where(a => myDesignIds.Contains(a.WorkItemId) && a.Stage == ApprovalStage.DesignReview)
            .Select(a => new { a.WorkItemId, a.CreatedAt, a.Decision, a.Reason })
            .ToListAsync(ct);
        var changesRequested = myDesigns
            .Select(d => (Design: d, Latest: reviews.Where(r => r.WorkItemId == d.Id && r.CreatedAt >= d.DesignedAt).MaxBy(r => r.CreatedAt)))
            .Where(x => x.Latest?.Decision == ApprovalDecision.Rejected)
            .Select(x => new WaitingItem(x.Design.Id, x.Design.Title, "changes requested: " + x.Latest!.Reason))
            .Take(MaxPerList)
            .ToList();

        // Build and review: decided with the domain's own rules on the (few) features in those stages.
        var buildWork = new List<WaitingItem>();
        var codeReviews = new List<WaitingItem>();
        var agentWorkToConfirm = new List<WaitingItem>();
        var escalated = new List<WaitingItem>();
        if (isDeveloper)
        {
            var inProgress = await items
                .Where(w => w.Type == WorkItemType.Feature
                    && (w.Status == WorkItemStatus.InDesign || w.Status == WorkItemStatus.InBuild || w.Status == WorkItemStatus.InReview))
                .AsSplitQuery() // one query per collection: rows do not multiply
                .Include(w => w.Approvals)
                .Include(w => w.Tasks)
                .ToListAsync(ct);
            // With no other developer, the builder's own fresh agent reviews their code, so it is listed for them.
            var onlyDeveloper = inProgress.Any(w => w.Status == WorkItemStatus.InReview && w.SubmittedForReviewById == me)
                && await db.IsOnlyDeveloperAsync(me, user.ProjectId, ct);
            // Agents confirm completion only when the project allows it, and a build they fail too often goes to a human: humans see both.
            var builders = inProgress.Select(w => w.SubmittedForReviewById ?? w.BuildStartedById).OfType<Guid>().Append(me).Distinct().ToList();
            var agents = (await db.People.Where(p => builders.Contains(p.Id) && p.Kind == PersonKind.Agent)
                .Select(p => p.Id).ToListAsync(ct)).ToHashSet();
            var iAmHuman = !agents.Contains(me);

            foreach (var w in inProgress.OrderBy(w => w.Priority ?? int.MaxValue))
            {
                var mine = w.ClaimedById == me || w.BuildStartedById == me || w.SubmittedForReviewById == me;
                var tasksDone = w.Tasks.Count(t => t.Status is WorkItemTaskStatus.Done or WorkItemTaskStatus.Skipped);
                var review = w.CodeReviewState(settings);
                var builtByAgent = (w.SubmittedForReviewById ?? w.BuildStartedById) is { } builder && agents.Contains(builder);

                if (iAmHuman && builtByAgent)
                {
                    var readyToComplete = w.IsReadyToConfirm(settings);
                    if (readyToComplete)
                    {
                        agentWorkToConfirm.Add(new WaitingItem(w.Id, w.Title, settings.AgentsMay(SettingKeys.AgentsCompleteFeature)
                            ? "built by an agent: an agent may complete it, or you can check it and confirm completion"
                            : w.ResultApprovedAt is not null ? "you approved the result: an agent completes it"
                            : $"built by agents: test it, then approve it (/hand-off approve {w.Ref}) or confirm completion yourself"));
                        continue;
                    }
                    if (w.Status is WorkItemStatus.InBuild or WorkItemStatus.InReview && w.IsEscalatedFromAgents(settings))
                    {
                        escalated.Add(new WaitingItem(w.Id, w.Title,
                            $"agents failed its code review {w.RejectedCodeReviews} times: a human builds it now"));
                        continue;
                    }
                }

                if (w.Status == WorkItemStatus.InDesign && w.QueuedJob(settings) == WorkItem.BuildJob && !w.IsClaimedAt(now))
                    buildWork.Add(new WaitingItem(w.Id, w.Title, $"ready to build (priority {w.Priority})"));
                else if (w.Status == WorkItemStatus.InBuild && mine)
                    buildWork.Add(new WaitingItem(w.Id, w.Title, review == CodeReviewState.ChangesRequested
                        ? "review asked for changes: see the findings"
                        : $"building: {tasksDone} of {w.Tasks.Count} tasks done"));
                else if (w.Status == WorkItemStatus.InReview && review == CodeReviewState.Passed && w.SubmittedForReviewById == me)
                    buildWork.Add(new WaitingItem(w.Id, w.Title, "review passed: confirm completion"));
                else if (w.Status == WorkItemStatus.InReview && review == CodeReviewState.NotRequired && mine)
                    buildWork.Add(new WaitingItem(w.Id, w.Title, "code review is off now: confirm completion"));
                else if (w.Status == WorkItemStatus.InReview && review == CodeReviewState.Pending
                    && (w.SubmittedForReviewById != me || onlyDeveloper) && !(w.IsClaimedAt(now) && w.ClaimedById != me))
                    codeReviews.Add(new WaitingItem(w.Id, w.Title, w.SubmittedForReviewById == me
                        ? $"your code: a fresh agent reviews it with /review. {w.ReviewSummary}"
                        : w.ReviewSummary));
            }
        }

        // Bugs: critical first. Developers see what to assess, fix or test; reporters see fixes ready for them to verify.
        var openBugs = await items
            .Where(w => w.Type == WorkItemType.Bug && w.Status != WorkItemStatus.Verified && w.Status != WorkItemStatus.Cancelled)
            .Select(w => new { w.Id, w.Title, w.Status, w.Severity, w.AuthorId, w.ClaimedById, w.ClaimExpiresAt, w.BugFixSummary, w.CreatedAt, w.ReporterQuestion, w.ReporterQuestionById })
            .ToListAsync(ct);
        var bugWork = !isDeveloper ? [] : openBugs
            .OrderBy(b => b.Severity == Severity.Critical ? 0 : 1).ThenBy(b => b.CreatedAt)
            .Select(b =>
            {
                var claimedByOther = b.ClaimedById != null && b.ClaimedById != me && b.ClaimExpiresAt > now;
                var severity = b.Severity == Severity.Critical ? "critical" : "minor";
                string? note = b.Status switch
                {
                    // Waiting for the reporter: not workable; the developer who asked sees that it waits.
                    _ when b.ReporterQuestion is not null => b.ReporterQuestionById == me ? $"{severity}: waiting for the reporter's answer" : null,
                    WorkItemStatus.Reported when !claimedByOther => $"{severity}: to assess",
                    WorkItemStatus.Partial or WorkItemStatus.Failed when !claimedByOther => $"{severity}: the fix was {b.Status.ToString().ToLowerInvariant()}, assess again",
                    WorkItemStatus.Assessing or WorkItemStatus.Fixing when b.ClaimedById == me => $"{severity}: you are {b.Status.ToString().ToLowerInvariant()} it",
                    // Nobody holds it (the claim expired, or a question to the reporter was answered): free to pick up again.
                    WorkItemStatus.Assessing when !claimedByOther => $"{severity}: to assess",
                    WorkItemStatus.Fixing when !claimedByOther => $"{severity}: to fix",
                    // The reporter sees it under yourBugsToVerify; listing it twice for them says nothing new.
                    WorkItemStatus.Testing when b.AuthorId != me => $"{severity}: fixed, to test",
                    _ => null,
                };
                return note is null ? null : new WaitingItem(b.Id, b.Title, note);
            })
            .OfType<WaitingItem>()
            .Take(MaxPerList)
            .ToList();
        var bugsToVerify = openBugs
            .Where(b => b.Status == WorkItemStatus.Testing && b.AuthorId == me)
            .Select(b => new WaitingItem(b.Id, b.Title, "fixed, please check: " + b.BugFixSummary))
            .Take(MaxPerList)
            .ToList();
        // Questions developers asked me about bugs I reported; the bug waits for my answer.
        var questions = openBugs
            .Where(b => b.AuthorId == me && b.ReporterQuestion is not null)
            .OrderBy(b => b.CreatedAt)
            .Select(b => new WaitingItem(b.Id, b.Title, "question about your bug: " + b.ReporterQuestion))
            .Take(MaxPerList)
            .ToList();

        // Project owners keep an eye on every open critical bug, whoever works on it.
        var isOwner = myRoles.Any(r => r.Name == BuiltInRoles.ProjectOwner);
        var criticalBugs = !isOwner ? [] : openBugs
            .Where(b => b.Severity == Severity.Critical)
            .OrderBy(b => b.CreatedAt)
            .Select(b => new WaitingItem(b.Id, b.Title, "critical bug: " + b.Status.ToString().ToLowerInvariant()
                + (b.ReporterQuestion is null ? "" : ", waiting for the reporter's answer")))
            .Take(MaxPerList)
            .ToList();

        var isAdministrator = myRoles.Any(r => BuiltInRoles.Administrators.Contains(r.Name));
        var syncProblems = !isAdministrator ? [] : await (
                from m in db.ExternalSyncMap.AsNoTracking()
                join c in db.ExternalConnections.AsNoTracking() on m.ConnectionId equals c.Id
                join w in items on m.WorkItemId equals w.Id
                where !m.IsExcluded && (m.IsMissingExternally || m.FailureCount > 0)
                orderby m.LastFailureAt
                select new WaitingItem(w.Id, w.Title,
                    m.IsMissingExternally ? "deleted in " + c.Name + ": recreate it or leave it out" : "sync to " + c.Name + " is failing: " + m.LastFailure))
            .Take(MaxPerList)
            .ToListAsync(ct);

        var claims = await items
            .Where(w => w.ClaimedById == me && w.ClaimExpiresAt > now)
            .OrderBy(w => w.ClaimExpiresAt)
            .Select(w => new { w.Id, w.Title, w.ClaimExpiresAt })
            .Take(MaxPerList)
            .ToListAsync(ct);

        // What the project's agents work on now: only humans see it, and only when the project has agents.
        var agentsAtWork = new List<WaitingItem>();
        if (!await db.People.AnyAsync(p => p.Id == me && p.Kind == PersonKind.Agent, ct))
        {
            agentsAtWork = (await (
                    from w in items
                    join p in db.People.AsNoTracking() on w.ClaimedById equals (Guid?)p.Id
                    where p.Kind == PersonKind.Agent && w.ClaimExpiresAt > now
                    orderby w.ClaimedAt
                    select new { w.Id, w.Title, p.Name, w.Status, w.ClaimExpiresAt })
                .Take(MaxPerList)
                .ToListAsync(ct))
                .Select(a => new WaitingItem(a.Id, a.Title, $"{a.Name} works on it ({a.Status})"))
                .ToList();
        }

        // Work the agent panel sent to a human review: for the human senior developers and project owners, who are told.
        var humanReviews = new List<WaitingItem>();
        if (myRoles.Any(r => r.Name is BuiltInRoles.SeniorDeveloper or BuiltInRoles.ProjectOwner)
            && !await db.People.AnyAsync(p => p.Id == me && p.Kind == PersonKind.Agent, ct))
        {
            var escalatedByPanel = await items.Where(w => w.PanelEscalated).Include(w => w.Approvals).OrderBy(w => w.CreatedAt).ToListAsync(ct);
            if (escalatedByPanel.Count > 0)
            {
                var agentIds = (await db.People.AsNoTracking().Where(p => p.Kind == PersonKind.Agent).Select(p => p.Id).ToListAsync(ct)).ToHashSet();
                humanReviews = escalatedByPanel
                    .Where(w => w.IsWaitingForHumanReview(settings, agentIds))
                    .Select(w => new WaitingItem(w.Id, w.Title,
                        $"the agent panel asks a human to decide the {WorkItem.GateName(w.PanelGate!.Value)}: read its comments"))
                    .Take(MaxPerList)
                    .ToList();
            }
        }

        // What agents left with a question or a problem: they go on only after a human acts.
        if (!await db.People.AnyAsync(p => p.Id == me && p.Kind == PersonKind.Agent, ct))
        {
            var left = await items
                .Where(w => w.WaitsForHuman != null && !WorkItemTransitions.FinishedStatuses.Contains(w.Status) && (isDeveloper || isOwner || w.AuthorId == me))
                .OrderBy(w => w.CreatedAt).Select(w => new { w.Id, w.Title, w.WaitsForHuman, w.WaitsForHumanReason }).Take(MaxPerList).ToListAsync(ct);
            humanReviews.AddRange(left.Select(w => new WaitingItem(w.Id, w.Title, w.WaitsForHuman == HumanNeed.Answer
                ? $"an agent asks: {w.WaitsForHumanReason} (answer with a comment)"
                : $"agents left it: {w.WaitsForHumanReason}")));
        }

        return new SessionStart(
            name,
            myRoles.Select(r => r.Name).Order().ToList(),
            approvals,
            clarifications,
            blocked,
            drafts,
            waitingForAnalysis,
            toConfirm,
            findings,
            withoutSet,
            readyForDesign,
            designReviews,
            changesRequested,
            buildWork.Take(MaxPerList).ToList(),
            codeReviews.Take(MaxPerList).ToList(),
            bugWork,
            bugsToVerify,
            questions,
            criticalBugs,
            syncProblems,
            claims.Select(c => new WaitingItem(c.Id, c.Title, FormattableString.Invariant($"claimed until {c.ClaimExpiresAt:yyyy-MM-dd HH:mm} UTC"))).ToList(),
            escalated.Take(MaxPerList).ToList(),
            agentWorkToConfirm.Take(MaxPerList).ToList(),
            agentsAtWork,
            humanReviews,
            await AutomaticAnalysis.FindAsync(db, user, now, ct));
    }
}
