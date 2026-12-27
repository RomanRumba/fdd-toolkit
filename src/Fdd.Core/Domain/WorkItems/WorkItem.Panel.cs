using System.Globalization;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Events;
using static System.FormattableString;

namespace Fdd.Core.Domain.WorkItems;

/// <summary>
/// Agents in full agentic work: each stage is done by a fresh agent that leaves a hand-off for the next one, and a
/// review gate is decided by a panel of fresh agents, the experts that the project chose for that gate.
/// </summary>
public sealed partial class WorkItem
{
    private readonly List<PanelVerdict> _panelVerdicts = [];

    public IReadOnlyCollection<PanelVerdict> PanelVerdicts => _panelVerdicts;

    public const string ReviseJob = "revise";
    public const string PanelJobPrefix = "panel-";
    public const int HandoffMinLength = 40;

    /// <summary>The gate of the latest panel round, and the version of the work it checked (see <see cref="GateSubject"/>).</summary>
    public ReviewGate? PanelGate { get; private set; }
    public string? PanelSubject { get; private set; }

    /// <summary>The number of the latest panel round, over all gates.</summary>
    public int PanelRound { get; private set; }

    /// <summary>
    /// The experts of the latest round, in the order they are asked. Fixed when the round starts, so a changed setting
    /// never leaves a round that nobody can finish. A list of names, see <see cref="PanelExperts"/>.
    /// </summary>
    public string PanelRoundExperts { get; private set; } = "";

    /// <summary>The experts that gave a verdict in the latest round (a list of names), and the worst verdict so far.</summary>
    public string PanelDone { get; private set; } = "";
    public PanelOutcome PanelWorst { get; private set; }

    /// <summary>Panel rounds in a row, at this gate, that found problems and sent the work back.</summary>
    public int PanelFailedRounds { get; private set; }

    /// <summary>The latest round sent the work to a human review. It stays there until the work at the gate changes.</summary>
    public bool PanelEscalated { get; private set; }

    /// <summary>A panel found problems in the analysis: the feature is analyzed again.</summary>
    public bool ReanalysisRequested { get; private set; }

    public static string PanelJobFor(string expert) => PanelJobPrefix + expert;

    /// <summary>The name of the expert that does a panel job, or null when it is a different job.</summary>
    public static string? ExpertOfJob(string? job) =>
        job is not null && job.StartsWith(PanelJobPrefix, StringComparison.Ordinal) && PanelExperts.IsName(job[PanelJobPrefix.Length..])
            ? job[PanelJobPrefix.Length..] : null;

    public static bool IsPanelJob(string? job) => ExpertOfJob(job) is not null;

    /// <summary>
    /// The review gate that waits for a decision, when agents could decide it: approval (only requests for a role or
    /// for an agent; a named human decides their own), confirmation of the analysis, design review or code review.
    /// Needs approvals loaded.
    /// </summary>
    public ReviewGate? PendingGate(Settings.ProjectSettings settings, IReadOnlySet<Guid> agentIds)
    {
        if (Type != WorkItemType.Feature)
            return null;
        switch (Status)
        {
            case WorkItemStatus.WaitingForApproval:
                var round = CurrentFeatureApprovals().ToList();
                return round.Any(a => a.Decision == ApprovalDecision.Rejected)
                    || !round.Any(a => a.Decision == ApprovalDecision.Pending && AgentMayDecide(a, agentIds))
                    ? null : ReviewGate.Feature;
            case WorkItemStatus.Accepted or WorkItemStatus.Analyzed when AnalysisAwaitingConfirmation:
                return ReviewGate.Analysis;
            case WorkItemStatus.InDesign when DesignState(settings) == WorkItems.DesignState.WaitingForReview:
                return ReviewGate.Design;
            case WorkItemStatus.InReview when CodeReviewState(settings) == WorkItems.CodeReviewState.Pending:
                return ReviewGate.Code;
            default:
                return null;
        }
    }

    private static bool AgentMayDecide(WorkItemApproval request, IReadOnlySet<Guid> agentIds) =>
        request.ApproverRoleId is not null || request.ApproverPersonId is { } person && agentIds.Contains(person);

    /// <summary>The panel sent the work at the waiting gate to a human, and the work did not change since. Needs approvals loaded.</summary>
    public bool IsWaitingForHumanReview(Settings.ProjectSettings settings, IReadOnlySet<Guid> agentIds) =>
        PanelEscalated && PendingGate(settings, agentIds) is { } gate && gate == PanelGate && GateSubject(gate) == PanelSubject;

    /// <summary>
    /// The number of the panel round that still waits for verdicts, or null. Its verdicts stay hidden from agents, so each
    /// expert decides alone. A round that a human ended, by deciding or by changing the work, is not open. Needs approvals loaded.
    /// </summary>
    public int? OpenPanelRoundNumber(Settings.ProjectSettings settings, IReadOnlySet<Guid> agentIds) =>
        PanelDone.Length > 0 && !IsPanelRoundComplete
        && PendingGate(settings, agentIds) is { } gate && gate == PanelGate && GateSubject(gate) == PanelSubject
            ? PanelRound : null;

    private bool IsPanelRoundComplete => !PanelExperts.Parse(PanelRoundExperts).Except(PanelExperts.Parse(PanelDone)).Any();

    /// <summary>
    /// The experts of the round at this gate: those of the open round, or those that a new round gets. After a round with
    /// problems, the three specialists take the place of the general expert, so doubtful work gets the full check.
    /// </summary>
    private IReadOnlyList<string> ExpertsAt(ReviewGate gate, Settings.ProjectSettings settings)
    {
        if (gate == PanelGate && GateSubject(gate) == PanelSubject)
            return PanelExperts.Parse(PanelRoundExperts);
        var experts = settings.ExpertsAt(gate);
        return gate == PanelGate && PanelFailedRounds > 0 && !PanelEscalated
            ? experts.SelectMany(e => e == PanelExperts.General ? PanelExperts.Specialists : [e]).Distinct().ToList()
            : experts;
    }

    /// <summary>How each verdict comment of a round starts.</summary>
    public static string PanelCommentPrefix(int round) => Invariant($"Agent panel, round {round},");

    /// <summary>The next panel job at the waiting gate: the first expert without a verdict in this round. Needs approvals loaded.</summary>
    public string? PanelJob(Settings.ProjectSettings settings, IReadOnlySet<Guid> agentIds)
    {
        if (PendingGate(settings, agentIds) is not { } gate || IsWaitingForHumanReview(settings, agentIds))
            return null;
        var done = gate == PanelGate && GateSubject(gate) == PanelSubject ? PanelExperts.Parse(PanelDone) : [];
        return ExpertsAt(gate, settings).Except(done).Select(PanelJobFor).FirstOrDefault();
    }

    /// <summary>
    /// The job an agent may take on this item. A review gate is a panel job, never one agent's decision. A feature whose
    /// approval was rejected goes back to its author, when that is an agent (revise). Needs approvals loaded.
    /// </summary>
    public string? AgentJob(Settings.ProjectSettings settings, IReadOnlySet<Guid> agentIds)
    {
        if (WaitsForHuman is not null)
            return null; // agents left it: a human answers or acts first
        if (PanelJob(settings, agentIds) is { } panel)
            return panel;
        if (PendingGate(settings, agentIds) is not null)
            return null; // a human review
        if (Type == WorkItemType.Feature && Status == WorkItemStatus.WaitingForApproval && agentIds.Contains(AuthorId)
            && CurrentFeatureApprovals().Any(a => a.Decision == ApprovalDecision.Rejected))
            return ReviseJob;
        var job = QueuedJob(settings);
        return job == ReviewJob ? null : job;
    }

    /// <summary>
    /// The version of the work at a gate. When it changes, the work was done again, and a new panel round starts. Each
    /// design and each submission of code asks for a new review, so their count is the version. An analysis is
    /// versioned by its time (in microseconds, because PostgreSQL keeps no finer time), and a new analysis also clears
    /// <see cref="PanelSubject"/>. Needs approvals loaded.
    /// </summary>
    private string? GateSubject(ReviewGate gate) => gate switch
    {
        ReviewGate.Feature => Invariant($"round {ApprovalRound}"),
        ReviewGate.Analysis => Micros(AnalyzedAt),
        ReviewGate.Design => Invariant($"design {_approvals.Count(a => a.Stage == ApprovalStage.DesignReview)}"),
        ReviewGate.Code => Invariant($"code {_approvals.Count(a => a.Stage == ApprovalStage.CodeReview)}"),
        _ => null,
    };

    /// <summary>The work at the gate is done again: the next verdict starts a new panel round.</summary>
    private void ForgetPanelSubject(ReviewGate gate)
    {
        if (PanelGate == gate)
            PanelSubject = null;
    }

    private static string? Micros(DateTime? at) => at is { } t ? (t.Ticks / 10).ToString(CultureInfo.InvariantCulture) : null;

    public static string GateName(ReviewGate gate) => gate switch
    {
        ReviewGate.Feature => "feature approval",
        ReviewGate.Analysis => "analysis confirmation",
        ReviewGate.Design => "design review",
        _ => "code review",
    };

    /// <summary>
    /// Records one expert's verdict at the waiting gate. The expert must hold the claim of the panel job. When the last
    /// verdict of the round is in, the worst one decides: all clear passes the gate; problems send the work back to an
    /// agent, until <c>agents.max-review-rounds</c> rounds in a row found problems; a human review stops the agents, and
    /// human senior developers and project owners are told. Needs approvals, panel verdicts and the newest document loaded.
    /// </summary>
    public Result<PanelResult> RecordPanelVerdict(
        Guid by, string expert, PanelOutcome outcome, string reason,
        Settings.ProjectSettings settings, IReadOnlySet<Guid> agentIds, DateTime now)
    {
        if (string.IsNullOrWhiteSpace(reason))
            return Error.Invalid("Say what you checked and what you found.");
        if (reason.Trim().Length > PanelVerdict.ReasonLength)
            return Error.Invalid($"Keep the verdict under {PanelVerdict.ReasonLength} characters.");
        if (PendingGate(settings, agentIds) is not { } gate)
            return Error.Conflict($"Nothing on this {TypeName} waits for a panel review ({Status}).");
        if (IsWaitingForHumanReview(settings, agentIds))
            return Error.Conflict("The panel sent this to a human review. A human decides it now.");
        if (!IsClaimedAt(now) || ClaimedById != by)
            return Error.Conflict($"Claim the panel job first (claim_job), then give the verdict.");

        var name = expert?.Trim().ToLowerInvariant() ?? "";
        var experts = ExpertsAt(gate, settings);
        if (!experts.Contains(name))
            return Error.Invalid($"\"{name}\" is not an expert of this round. The {GateName(gate)} has: {string.Join(", ", experts)}. Give the name in your panel job.");
        var subject = GateSubject(gate);
        if (gate != PanelGate || subject != PanelSubject)
            OpenPanelRound(gate, subject, experts);
        if (PanelExperts.Parse(PanelDone).Contains(name))
            return Error.Conflict($"The {name} expert gave a verdict in this round already.");

        var text = reason.Trim();
        _panelVerdicts.Add(new PanelVerdict(Id, gate, PanelRound, experts.Count, name, by, outcome, text));
        _comments.Add(new WorkItemComment(Id, CommentSource.Panel, by,
            Invariant($"{PanelCommentPrefix(PanelRound)} {GateName(gate)}, {name} expert: {OutcomeText(outcome)}.\n{text}")));
        PanelDone = PanelExperts.Join([.. PanelExperts.Parse(PanelDone), name]);
        if (outcome > PanelWorst)
            PanelWorst = outcome;
        ClearClaim();

        if (!IsPanelRoundComplete)
            return new PanelResult(gate, PanelRound, PanelStep.Waiting);

        var findings = string.Join("\n", _panelVerdicts
            .Where(v => v.Round == PanelRound && v.Outcome == PanelWorst)
            .Select(v => $"- {v.Expert}: {v.Reason}"));

        if (PanelWorst == PanelOutcome.HumanReview)
            return Escalate(gate, by, $"The agent panel asks for a human review of the {GateName(gate)}:\n{findings}");

        if (PanelWorst == PanelOutcome.Problems)
        {
            PanelFailedRounds++;
            if (PanelFailedRounds >= settings.AgentsMaxReviewRounds)
            {
                return Escalate(gate, by, Invariant(
                    $"The agent panel found problems in the {GateName(gate)} {PanelFailedRounds} times in a row ({Settings.SettingKeys.AgentsMaxReviewRounds}). A human decides now. The last findings:\n{findings}"));
            }
            var sentBack = SendBack(gate, by, $"The agent panel found problems. Fix them:\n{findings}", agentIds, now);
            return sentBack.IsSuccess ? new PanelResult(gate, PanelRound, PanelStep.SentBack, findings) : sentBack.Error;
        }

        PanelFailedRounds = 0;
        var passed = Pass(gate, by, settings, agentIds, now);
        return passed.IsSuccess ? new PanelResult(gate, PanelRound, PanelStep.Passed) : passed.Error;
    }

    private static string OutcomeText(PanelOutcome outcome) => outcome switch
    {
        PanelOutcome.Clear => "clear",
        PanelOutcome.Problems => "problems to fix",
        _ => "a human must decide",
    };

    private void OpenPanelRound(ReviewGate gate, string? subject, IReadOnlyList<string> experts)
    {
        // A new gate, or a human decided after the panel sent the work to them: count the failed rounds again.
        if (gate != PanelGate || PanelEscalated)
            PanelFailedRounds = 0;
        PanelGate = gate;
        PanelSubject = subject;
        PanelRound++;
        PanelRoundExperts = PanelExperts.Join(experts);
        PanelDone = "";
        PanelWorst = PanelOutcome.Clear;
        PanelEscalated = false;
    }

    private Result<PanelResult> Escalate(ReviewGate gate, Guid by, string reason)
    {
        PanelEscalated = true;
        Raise(new HumanReviewRequested(Id, ProjectId, GateName(gate), reason, by));
        return new PanelResult(gate, PanelRound, PanelStep.HumanReview, reason);
    }

    private static string Limit(string text) => text.Length <= 4000 ? text : text[..3999] + "…";

    private Result SendBack(ReviewGate gate, Guid by, string reason, IReadOnlySet<Guid> agentIds, DateTime now)
    {
        ForgetPanelSubject(gate);
        var limited = Limit(reason);
        switch (gate)
        {
            case ReviewGate.Feature:
                foreach (var request in CurrentFeatureApprovals().Where(a => a.Decision == ApprovalDecision.Pending && AgentMayDecide(a, agentIds)).ToList())
                {
                    request.Decide(by, ApprovalDecision.Rejected, limited, now);
                    Raise(new ApprovalDecisionRecorded(Id, ProjectId, by, ApprovalDecision.Rejected, request.Reason));
                }
                return Result.Ok();
            case ReviewGate.Analysis:
                AnalysisAwaitingConfirmation = false;
                ReanalysisRequested = true;
                return Result.Ok();
            case ReviewGate.Design:
                var design = LatestDesignReview()!;
                design.Decide(by, ApprovalDecision.Rejected, limited, now);
                Raise(new DesignReviewed(Id, ProjectId, by, DesignedById!.Value, ApprovalDecision.Rejected, design.Reason));
                return Result.Ok();
            default:
                var code = LatestCodeReview()!;
                code.Decide(by, ApprovalDecision.Rejected, limited, now);
                Raise(new CodeReviewed(Id, ProjectId, by, SubmittedForReviewById!.Value, false, code.Reason));
                return ChangeStatus(WorkItemStatus.InBuild, by);
        }
    }

    private string PassedReason =>
        $"The agent panel ({string.Join(", ", PanelExperts.Parse(PanelRoundExperts))}) found nothing to fix and nothing a human must decide.";

    private Result Pass(ReviewGate gate, Guid by, Settings.ProjectSettings settings, IReadOnlySet<Guid> agentIds, DateTime now)
    {
        switch (gate)
        {
            case ReviewGate.Feature:
                var round = CurrentFeatureApprovals().ToList();
                foreach (var request in round.Where(a => a.Decision == ApprovalDecision.Pending && AgentMayDecide(a, agentIds)))
                {
                    request.Decide(by, ApprovalDecision.Approved, PassedReason, now);
                    Raise(new ApprovalDecisionRecorded(Id, ProjectId, by, ApprovalDecision.Approved, request.Reason));
                }
                if (!MeetsApprovalRules(round, settings))
                    return Result.Ok(); // a named human still decides
                _documents.MaxBy(d => d.Version)?.MarkApproved();
                return ChangeStatus(WorkItemStatus.Accepted, by);
            case ReviewGate.Analysis:
                // An unsure core estimate counts as core: its design is then reviewed by a panel too.
                return ConfirmAnalysis(by, CoreNeedsConfirmation ? true : null);
            case ReviewGate.Design:
                var design = LatestDesignReview()!;
                design.Decide(by, ApprovalDecision.Approved, PassedReason, now);
                Raise(new DesignReviewed(Id, ProjectId, by, DesignedById!.Value, ApprovalDecision.Approved, design.Reason));
                return Result.Ok();
            default:
                var code = LatestCodeReview()!;
                code.Decide(by, ApprovalDecision.Approved, PassedReason, now);
                Raise(new CodeReviewed(Id, ProjectId, by, SubmittedForReviewById!.Value, true, code.Reason));
                return Result.Ok();
        }
    }

    // ---- Hand-offs ----

    /// <summary>The jobs a hand-off can be for.</summary>
    public static bool IsKnownJob(string job) =>
        job is AnalyzeJob or DesignJob or BuildJob or ReviewJob or CompleteJob or AssessJob or FixJob or ReviseJob || IsPanelJob(job);

    /// <summary>
    /// What a stage leaves for the next one, which starts with a fresh agent that saw none of this work: what was done
    /// and why, where it is, what is open, and what the next stage must do or check.
    /// </summary>
    public Result<Guid> RecordHandoff(Guid by, string job, string text)
    {
        var name = job?.Trim().ToLowerInvariant() ?? "";
        if (!IsKnownJob(name))
            return Error.Invalid($"\"{job}\" is not a job. Give the job you did, as claim_job named it.");
        if (string.IsNullOrWhiteSpace(text) || text.Trim().Length < HandoffMinLength)
            return Error.Invalid(
                $"The next stage starts with a fresh agent that knows only what you write here. Write at least {HandoffMinLength} characters: what you did and why, where it is, what is open, and what the next stage must do.");
        var comment = new WorkItemComment(Id, CommentSource.Handoff, by, text.Trim(), stage: name);
        _comments.Add(comment);
        return comment.Id;
    }
}
