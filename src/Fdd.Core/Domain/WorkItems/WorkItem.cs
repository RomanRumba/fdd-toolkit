using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Events;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.Schema;
using Fdd.Core.Settings;
using static System.FormattableString;

namespace Fdd.Core.Domain.WorkItems;

/// <summary>A feature or a bug. The aggregate root for everything recorded against it.</summary>
/// <remarks>
/// Versioned: any change to the item or one of its parts (an approval, a task, a comment) bumps <see cref="Version"/>,
/// so two people acting on the same item at once cannot both save from what they read; the second command runs again.
/// </remarks>
public sealed partial class WorkItem : AggregateRoot, IVersioned
{
    private readonly List<WorkItemClass> _classes = [];
    private readonly List<WorkItemApproval> _approvals = [];
    private readonly List<WorkItemComment> _comments = [];
    private readonly List<WorkItemStatusHistory> _statusHistory = [];
    private readonly List<WorkItemRequirement> _requirements = [];
    private readonly List<WorkItemTask> _tasks = [];
    private readonly List<WorkItemDocument> _documents = [];
    private readonly List<WorkItemDependency> _dependencies = [];

    private WorkItem() { }

    public long Version { get; private set; }

    public Guid ProjectId { get; private set; }
    public WorkItemType Type { get; private set; }
    public string Title { get; private set; } = "";
    public string Description { get; private set; } = "";
    public WorkItemStatus Status { get; private set; }
    public Guid AuthorId { get; private set; }

    /// <summary>The primary class owner, decided by /analyze.</summary>
    public Guid? OwnerClassId { get; private set; }

    /// <summary>Optional link from a bug, or a reopened item, to a single feature.</summary>
    public Guid? RelatedFeatureId { get; private set; }

    /// <summary>The FDD feature set this feature belongs to; null while it is in none.</summary>
    public Guid? FeatureSetId { get; private set; }

    /// <summary>The vision this feature was added for, and the number of the criterion it helps to meet.</summary>
    public Guid? VisionId { get; private set; }
    public int? VisionCriterion { get; private set; }

    internal void ServeVision(Guid visionId, int criterion) => (VisionId, VisionCriterion) = (visionId, criterion);

    /// <summary>Path of the feature file under docs/features/, while one exists in the repo.</summary>
    public string? FeatureFilePath { get; private set; }

    public int? Priority { get; private set; }
    public SchemaImpact? SchemaImpact { get; private set; }
    public Difficulty? Difficulty { get; private set; }
    public Severity? Severity { get; private set; }
    public string? RejectionReason { get; private set; }

    public bool TouchesCoreSystem { get; private set; }
    public double? CoreLikelihood { get; private set; }
    public string? CoreReasons { get; private set; }

    /// <summary>Set when an update makes the earlier analysis and design out of date.</summary>
    public bool IsStale { get; private set; }

    /// <summary>The core likelihood fell between the cutoffs; a developer decides whether it touches the core.</summary>
    public bool CoreNeedsConfirmation { get; private set; }

    /// <summary>An analysis is saved and waits for a developer to confirm its schema changes and owner.</summary>
    public bool AnalysisAwaitingConfirmation { get; private set; }

    public Guid? AnalyzedById { get; private set; }
    public DateTime? AnalyzedAt { get; private set; }

    /// <summary>The developer's technical approach from /design, in their words. The full design is in the feature file.</summary>
    public string? DesignApproach { get; private set; }
    public Guid? DesignedById { get; private set; }
    public DateTime? DesignedAt { get; private set; }

    public Guid? BuildStartedById { get; private set; }
    public DateTime? BuildStartedAt { get; private set; }

    /// <summary>Who sent the built code for review: the builder, who should not review it.</summary>
    public Guid? SubmittedForReviewById { get; private set; }
    public DateTime? SubmittedForReviewAt { get; private set; }

    /// <summary>The builder's summary for the reviewer: what changed and where.</summary>
    public string? ReviewSummary { get; private set; }

    /// <summary>
    /// How the built code differs from the analysis and the design, with the reasons, or "none". The code may change during
    /// the build; this keeps the record true. <see cref="DesignApproach"/> stays as it was designed.
    /// </summary>
    public string? AsBuilt { get; private set; }

    public const string AsBuiltMissing =
        "Say how the code differs from the analysis and the design, and why (asBuilt), or \"none\". " +
        "First correct the feature file, so its sections describe the code that was built.";

    public Guid? CompletedById { get; private set; }
    public DateTime? CompletedAt { get; private set; }

    public const int DeliveredInLength = 500;

    /// <summary>
    /// The pull request or commit that delivered the feature when it was built outside the toolkit (/sync-code); null
    /// for a feature built here. Such a feature has no approval, design or code review on record.
    /// </summary>
    public string? DeliveredIn { get; private set; }

    /// <summary>The short reference commit messages carry, so code can be traced to the feature: FDD-1a2b3c4d.</summary>
    public string Ref => RefFor(Id);

    public static string RefFor(Guid id) => "FDD-" + id.ToString("N")[^8..];

    /// <summary>A full update starts a new approval round; earlier decisions stay on record.</summary>
    public int ApprovalRound { get; private set; } = 1;

    public Guid? ClaimedById { get; private set; }
    public DateTime? ClaimedAt { get; private set; }
    public DateTime? ClaimExpiresAt { get; private set; }

    public IReadOnlyCollection<WorkItemClass> Classes => _classes;

    /// <summary>
    /// A class was merged into another: links to it, and ownership, move to the other class. Needs classes loaded.
    /// Returns whether anything changed.
    /// </summary>
    public bool ReplaceClass(Guid from, Guid into)
    {
        var changed = false;
        if (OwnerClassId == from)
        {
            OwnerClassId = into;
            changed = true;
        }
        if (_classes.FirstOrDefault(c => c.ClassProfileId == from) is { } link)
        {
            _classes.Remove(link);
            if (_classes.All(c => c.ClassProfileId != into))
                _classes.Add(new WorkItemClass(Id, into));
            changed = true;
        }
        return changed;
    }
    public IReadOnlyCollection<WorkItemApproval> Approvals => _approvals;
    public IReadOnlyCollection<WorkItemComment> Comments => _comments;
    public IReadOnlyCollection<WorkItemStatusHistory> StatusHistory => _statusHistory;
    public IReadOnlyCollection<WorkItemRequirement> Requirements => _requirements;
    public IReadOnlyCollection<WorkItemTask> Tasks => _tasks;
    public IReadOnlyCollection<WorkItemDocument> Documents => _documents;
    public IReadOnlyCollection<WorkItemDependency> Dependencies => _dependencies;

    public static WorkItem CreateFeature(Guid projectId, Guid authorId, string title, string description, Guid? relatedFeatureId = null)
    {
        var feature = Create(WorkItemType.Feature, projectId, authorId, title, description, severity: null);
        feature.RelatedFeatureId = relatedFeatureId;
        return feature;
    }

    public static WorkItem ReportBug(
        Guid projectId, Guid authorId, string title, string description, Severity severity, Guid? relatedFeatureId = null)
    {
        var bug = Create(WorkItemType.Bug, projectId, authorId, title, description, severity);
        bug.RelatedFeatureId = relatedFeatureId;
        return bug;
    }

    /// <summary>Reports a bug with its full report (the interview's write-up) as the first document version.</summary>
    public static WorkItem ReportBug(
        Guid projectId, Guid authorId, string title, string summary, string report, Severity severity, Guid? relatedFeatureId)
    {
        var bug = ReportBug(projectId, authorId, title, summary, severity, relatedFeatureId);
        if (!string.IsNullOrWhiteSpace(report))
            bug.AddVersion(report, authorId);
        return bug;
    }

    private static WorkItem Create(
        WorkItemType type, Guid projectId, Guid authorId, string title, string description, Severity? severity)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        var item = new WorkItem
        {
            ProjectId = projectId,
            Type = type,
            AuthorId = authorId,
            Title = title.Trim(),
            Description = description?.Trim() ?? "",
            Severity = severity,
            Status = WorkItemTransitions.InitialStatus(type),
        };
        item._statusHistory.Add(new WorkItemStatusHistory(item.Id, from: null, item.Status, authorId));
        item.Raise(new StatusChanged(item.Id, projectId, null, item.Status, authorId));
        return item;
    }

    /// <summary>
    /// Saves the feature's write-up as a new draft version, in the database only (no file in the repo).
    /// Saving unchanged content returns the latest version without adding one.
    /// Needs the latest document loaded (at least the newest version) to number the new one.
    /// </summary>
    public Result<int> SaveDraft(Guid by, string content)
    {
        if (Type != WorkItemType.Feature)
            return Error.Conflict("Only features have drafts.");
        if (by != AuthorId)
            return Error.Denied("Only the author can change the draft.");
        if (Status != WorkItemStatus.Draft)
            return Error.Conflict($"The feature is {Status}; its draft can be changed only while it is a draft.");
        if (string.IsNullOrWhiteSpace(content))
            return Error.Invalid("The draft is empty.");

        AddVersion(content, by);
        return _documents.Max(d => d.Version);
    }

    /// <summary>
    /// Gives a draft to another author, for example a feature a senior developer derived from the domain model, handed
    /// to the stakeholder who will complete and submit it. Only the author, or a project owner (<paramref name="byOwner"/>),
    /// hands a draft over; the handler checks that the new author may create features.
    /// </summary>
    public Result HandOver(Guid by, bool byOwner, Guid to)
    {
        if (Type != WorkItemType.Feature || Status != WorkItemStatus.Draft)
            return Error.Conflict($"Only a draft feature is handed over; {Ref} is {(Type == WorkItemType.Bug ? "a bug" : Status.ToString())}.");
        if (by != AuthorId && !byOwner)
            return Error.Denied("Only the author or a project owner can hand a draft over.");
        if (to == AuthorId)
            return Result.Ok();
        AuthorId = to;
        return Result.Ok();
    }

    /// <summary>
    /// Sends a draft feature for approval and names the required approvers (people or roles). Every named approver
    /// must approve, and nobody approves their own feature. When the project needs no approvals
    /// (<c>approvals.minimum</c> 0, as in solo) and nobody is named, the feature is accepted at once. So is a feature for
    /// an approved vision (<paramref name="approvedByVision"/>), when the project lets agents approve features: when the
    /// project wants approvals, the agent panel approves it for the stakeholders; else it is accepted at once.
    /// </summary>
    public Result Submit(Guid by, IReadOnlyList<ApproverRef> approvers, ProjectSettings settings, bool approvedByVision = false, bool addedForVision = false)
    {
        if (Type != WorkItemType.Feature)
            return Error.Conflict("Only features go through approval. Bug fixes do not need approval.");
        if (by != AuthorId)
            return Error.Denied("Only the author can submit a feature.");
        if (approvers.Distinct().Count() != approvers.Count)
            return Error.Invalid("The same approver is named twice.");
        if (approvers.Count < settings.MinimumApprovals && !approvedByVision)
            return Error.Invalid(settings.MinimumApprovals == 1
                ? "Name an approver, a person or a role."
                : $"This project needs {settings.MinimumApprovals} approvals, so name at least {settings.MinimumApprovals} approvers.");
        if (approvers.Any(a => a.PersonId == AuthorId))
            return Error.Invalid("Nobody approves their own feature. Name someone else, or a role.");

        var moved = ChangeStatus(WorkItemStatus.WaitingForApproval, by);
        if (!moved.IsSuccess)
            return moved;

        foreach (var approver in approvers)
            _approvals.Add(new WorkItemApproval(Id, ApprovalStage.Feature, ApprovalRound, approver.PersonId, approver.RoleId));
        // A feature that an agent added for the vision always passes the approval gate, also when the project wants no
        // approvals: the agent panel decides for the stakeholders, or a human when agents may not approve features.
        if (addedForVision && approvers.Count == 0)
        {
            var stakeholders = BuiltInRoles.All.Single(r => r.Name == BuiltInRoles.Stakeholder).Id;
            _approvals.Add(new WorkItemApproval(Id, ApprovalStage.Feature, ApprovalRound, personId: null, roleId: stakeholders));
        }

        Raise(new FeatureSubmitted(Id, ProjectId, ApprovalRound, approvers));
        if (CurrentFeatureApprovals().Any())
            return Result.Ok();

        // No approval needed: accepted as submitted, and that version is the approved one.
        _documents.MaxBy(d => d.Version)?.MarkApproved();
        return ChangeStatus(WorkItemStatus.Accepted, by);
    }

    /// <summary>
    /// Records an approver's decision in the current round, then accepts the feature if the approval rules
    /// are now met. A person decides once per round but may change their vote; a rejection blocks
    /// acceptance until it is changed or the feature is updated.
    /// </summary>
    public Result RecordDecision(
        Approver approver, ApprovalDecision decision, string? reason, ProjectSettings settings, DateTime at)
    {
        if (Status != WorkItemStatus.WaitingForApproval)
            return Error.Conflict($"The feature is {Status}, not waiting for approval.");
        if (decision == ApprovalDecision.Pending)
            return Error.Invalid("A decision is approve or reject.");
        if (decision == ApprovalDecision.Rejected && string.IsNullOrWhiteSpace(reason))
            return Error.Invalid("Give a reason for the rejection.");

        var round = CurrentFeatureApprovals().ToList();
        var request =
            round.FirstOrDefault(a => a.DecidedById == approver.PersonId) ??
            round.FirstOrDefault(a => a.Decision == ApprovalDecision.Pending && a.ApproverPersonId == approver.PersonId) ??
            round.FirstOrDefault(a => a.Decision == ApprovalDecision.Pending && a.CanBeDecidedBy(approver));
        if (approver.PersonId == AuthorId)
            return Error.Denied("Nobody approves their own feature: another approver decides.");
        if (request is null)
            return Error.Denied("You are not a required approver of this feature, and no role you hold is.");

        request.Decide(approver.PersonId, decision, reason, at);
        Raise(new ApprovalDecisionRecorded(Id, ProjectId, approver.PersonId, decision, request.Reason));

        if (!MeetsApprovalRules(round, settings))
            return Result.Ok();

        // Keep the version that was approved, so later changes can be compared against it.
        _documents.MaxBy(d => d.Version)?.MarkApproved();
        return ChangeStatus(WorkItemStatus.Accepted, approver.PersonId);
    }

    // ---- AI work queue ----

    /// <summary>Whether the item is waiting for AI work a developer can claim (for now: analysis).</summary>
    public const string AnalyzeJob = "analyze";
    public const string DesignJob = "design";
    public const string BuildJob = "build";
    public const string ReviewJob = "review";
    public const string CompleteJob = "complete";
    public const string AssessJob = "assess";
    public const string FixJob = "fix";

    /// <summary>
    /// The AI job waiting on this item, if any: analysis of an accepted feature, or the design of an analyzed one
    /// whose analysis is confirmed (a priority only orders the work; it is not needed). Needs approvals loaded.
    /// </summary>
    public string? QueuedJob(ProjectSettings settings) => Status switch
    {
        // Bugs: assess (again, after a partial or failed fix), then fix. Testing is the reporter's or a developer's verdict.
        _ when IsWaitingForReporter => null, // a question to the reporter is open
        WorkItemStatus.Reported or WorkItemStatus.Assessing or WorkItemStatus.Partial or WorkItemStatus.Failed => AssessJob,
        WorkItemStatus.Fixing => FixJob,
        _ when Type != WorkItemType.Feature => null,

        WorkItemStatus.Accepted or WorkItemStatus.Analyzed when ReanalysisRequested && !AnalysisAwaitingConfirmation => AnalyzeJob,
        WorkItemStatus.Accepted when !AnalysisAwaitingConfirmation => AnalyzeJob,
        WorkItemStatus.Analyzed when IsPlannable => DesignJob,
        WorkItemStatus.InDesign when DesignState(settings) == WorkItems.DesignState.Ready => BuildJob,
        WorkItemStatus.InDesign when DesignState(settings) == WorkItems.DesignState.ChangesRequested => DesignJob,
        WorkItemStatus.InBuild => BuildJob,
        WorkItemStatus.InReview when CodeReviewState(settings) == WorkItems.CodeReviewState.Pending => ReviewJob,
        WorkItemStatus.InReview when CodeReviewState(settings) == WorkItems.CodeReviewState.Passed => CompleteJob,
        _ => null,
    };

    public bool IsClaimedAt(DateTime now) => ClaimedById is not null && ClaimExpiresAt > now;

    private const string BuilderReviewDenied =
        "Someone other than the builder reviews the code. The builder's own fresh agent may review it only when no other developer is in the project.";

    /// <summary>
    /// Claims the queued job so no other developer runs it at the same time. A claim expires, so a job
    /// is never stuck; the claimant can renew theirs by claiming again. The builder may claim the review of their own
    /// code only when <paramref name="builderMayReview"/>: nobody else in the project can review it.
    /// </summary>
    public Result Claim(Guid by, DateTime now, ProjectSettings settings, bool builderMayReview = false, string? job = null)
    {
        job ??= QueuedJob(settings);
        if (job is null)
            return Error.Conflict(IsWaitingForReporter
                ? $"\"{Title}\" waits for the reporter's answer to: \"{ReporterQuestion}\". It comes back when they answer."
                : Status == WorkItemStatus.Analyzed
                ? $"\"{Title}\" is not ready to design: its analysis waits for confirmation, or for the decision whether it touches the core system."
                : $"Nothing is waiting for AI work on this {TypeName} ({Status}).");
        var duration = settings.ClaimDuration;
        if (IsClaimedAt(now) && ClaimedById != by)
            return Error.Conflict(Invariant($"Another developer claimed this until {ClaimExpiresAt:yyyy-MM-dd HH:mm} UTC."));
        if (job == ReviewJob && by == SubmittedForReviewById && !builderMayReview)
            return Error.Denied(BuilderReviewDenied);

        // Claiming a reported bug, or one whose fix was not good enough, starts (again) its assessment.
        if (Status is WorkItemStatus.Reported or WorkItemStatus.Partial or WorkItemStatus.Failed)
        {
            var assessing = ChangeStatus(WorkItemStatus.Assessing, by);
            if (!assessing.IsSuccess)
                return assessing;
        }

        // Claiming the build of a ready design starts the build: from here on, a change is a new feature.
        if (job == BuildJob && Status == WorkItemStatus.InDesign)
        {
            var started = ChangeStatus(WorkItemStatus.InBuild, by);
            if (!started.IsSuccess)
                return started;
            BuildStartedById = by;
            BuildStartedAt = now;
        }

        ClaimedById = by;
        ClaimedAt = now;
        ClaimExpiresAt = now + duration;
        return Result.Ok();
    }

    public Result Release(Guid by, bool byProjectOwner)
    {
        if (ClaimedById is null)
            return Error.Conflict("Nobody has claimed this.");
        if (ClaimedById != by && !byProjectOwner)
            return Error.Denied("Only the developer who claimed it, or a project owner, can release it.");
        ClearClaim();
        return Result.Ok();
    }

    /// <summary>
    /// Records where the client agent wrote the feature file. The server never writes into a repo;
    /// it only keeps what the agent reports.
    /// </summary>
    public Result RecordFeatureFile(Guid by, string path, DateTime now)
    {
        if (Type != WorkItemType.Feature)
            return Error.Conflict("Only features have a feature file.");
        if (Status is not (WorkItemStatus.Accepted or WorkItemStatus.Analyzed or WorkItemStatus.InDesign
            or WorkItemStatus.InBuild or WorkItemStatus.InReview))
            return Error.Conflict($"A feature file exists only after acceptance; the feature is {Status}.");
        if (IsClaimedAt(now) && ClaimedById != by)
            return Error.Conflict("Another developer has claimed this feature.");

        FeatureFilePath = path;
        return Result.Ok();
    }

    // ---- Clarification, update, cancel ----

    /// <summary>
    /// Developers send a feature back as too vague or unworkable. The file's content is saved back as a new
    /// version and the file leaves the repo, so it drops out of the planning list until it is clarified.
    /// </summary>
    public Result RequestClarification(Guid by, string comment, string? currentFileContent)
    {
        if (Status is not (WorkItemStatus.Accepted or WorkItemStatus.Analyzed))
            return Error.Conflict($"Clarification can be asked during analysis; the {TypeName} is {Status}.");
        if (string.IsNullOrWhiteSpace(comment))
            return Error.Invalid("Say what needs clarifying.");

        var moved = ChangeStatus(WorkItemStatus.NeedsClarification, by);
        if (!moved.IsSuccess)
            return moved;

        _comments.Add(new WorkItemComment(Id, CommentSource.Person, by, comment.Trim()));
        if (!string.IsNullOrWhiteSpace(currentFileContent))
            AddVersion(currentFileContent, by);
        FeatureFilePath = null;
        ClearClaim();
        return Result.Ok();
    }

    /// <summary>
    /// Stakeholders answer a clarification request with a revised write-up. A minor clarification goes
    /// straight back to analysis; a material change to the use case needs approval again.
    /// The agent judges which by comparing with the approved version, and a stakeholder can override it.
    /// </summary>
    public Result ResolveClarification(Guid by, bool byStakeholder, string content, bool materialChange)
    {
        if (Status != WorkItemStatus.NeedsClarification)
            return Error.Conflict($"The {TypeName} is {Status}, not waiting for clarification.");
        if (by != AuthorId && !byStakeholder)
            return Error.Denied("Only the author or a stakeholder can answer a clarification request.");
        if (string.IsNullOrWhiteSpace(content))
            return Error.Invalid("Send the revised write-up.");

        AddVersion(content, by);
        HumanActed();
        return materialChange
            ? StartNewApprovalRound(by)
            : ChangeStatus(WorkItemStatus.Accepted, by);
    }

    /// <summary>
    /// Changes a feature after it was written up, up to the start of build; after that a change is a new feature.
    /// All approvals are reset, earlier analysis and design are kept but marked stale, and the file leaves the repo
    /// while it waits for approval again.
    /// </summary>
    public Result Update(Guid by, bool byStakeholder, string content)
    {
        if (Type != WorkItemType.Feature)
            return Error.Conflict("Only features are updated this way.");
        if (by != AuthorId && !byStakeholder)
            return Error.Denied("Only the author or a stakeholder can update a feature.");
        if (Status == WorkItemStatus.Draft)
            return Error.Conflict("The feature is still a draft: save the draft instead, then submit it.");
        if (Status is not (WorkItemStatus.WaitingForApproval or WorkItemStatus.Accepted or WorkItemStatus.NeedsClarification
            or WorkItemStatus.Analyzed or WorkItemStatus.InDesign))
            return Error.Conflict($"The feature is {Status}. After build starts, a change is a new feature.");
        if (string.IsNullOrWhiteSpace(content))
            return Error.Invalid("Send the updated write-up.");

        if (Status is WorkItemStatus.Analyzed or WorkItemStatus.InDesign)
            IsStale = true;
        AddVersion(content, by);
        HumanActed();
        FeatureFilePath = null;
        ClearClaim();
        return StartNewApprovalRound(by);
    }

    /// <summary>The author or a project owner can cancel a work item at any stage before it ends.</summary>
    public Result Cancel(Guid by, bool byProjectOwner, string reason)
    {
        if (by != AuthorId && !byProjectOwner)
            return Error.Denied("Only the author or a project owner can cancel it.");
        if (string.IsNullOrWhiteSpace(reason))
            return Error.Invalid("Give a reason for cancelling.");

        var moved = ChangeStatus(WorkItemStatus.Cancelled, by);
        if (!moved.IsSuccess)
            return moved;

        _comments.Add(new WorkItemComment(Id, CommentSource.Person, by, $"Cancelled: {reason.Trim()}"));
        FeatureFilePath = null;
        ClearClaim();
        return Result.Ok();
    }

    private Result StartNewApprovalRound(Guid by)
    {
        var approvers = CurrentFeatureApprovals()
            .Select(a => a.ApproverPersonId is { } p ? ApproverRef.Person(p) : ApproverRef.Role(a.ApproverRoleId!.Value))
            .Distinct()
            .ToList();
        if (Status != WorkItemStatus.WaitingForApproval)
        {
            var moved = ChangeStatus(WorkItemStatus.WaitingForApproval, by);
            if (!moved.IsSuccess)
                return moved;
        }

        ApprovalRound++;
        foreach (var approver in approvers)
            _approvals.Add(new WorkItemApproval(Id, ApprovalStage.Feature, ApprovalRound, approver.PersonId, approver.RoleId));
        Raise(new FeatureSubmitted(Id, ProjectId, ApprovalRound, approvers));
        if (approvers.Count > 0)
            return Result.Ok();

        // Submitted with no approvers (the project needs none): the new version is accepted as it is, like the first.
        _documents.MaxBy(d => d.Version)?.MarkApproved();
        return ChangeStatus(WorkItemStatus.Accepted, by);
    }

    /// <summary>Adds a document version unless the content equals the latest loaded one.</summary>
    private void AddVersion(string content, Guid by)
    {
        var latest = _documents.MaxBy(d => d.Version);
        var hash = WorkItemDocument.Hash(content);
        if (latest?.ContentHash == hash)
            return;
        _documents.Add(new WorkItemDocument(Id, (latest?.Version ?? 0) + 1, content, hash, by));
    }

    private void ClearClaim()
    {
        ClaimedById = null;
        ClaimedAt = null;
        ClaimExpiresAt = null;
    }

    // ---- Planning ----

    /// <summary>
    /// Ready for stakeholders to prioritize: analyzed and confirmed. The core decision is part of the confirmation, so
    /// a feature that touches the core system needs nothing more here.
    /// </summary>
    public bool IsPlannable =>
        Type == WorkItemType.Feature && Status == WorkItemStatus.Analyzed && !AnalysisAwaitingConfirmation && !ReanalysisRequested;

    /// <summary>
    /// Puts a feature in a feature set, or takes it out with null. Bugs are not grouped, and finished or dropped
    /// features keep the set they had, so the progress report of a set does not change after the fact.
    /// </summary>
    public Result PlaceInFeatureSet(Guid? featureSetId)
    {
        if (Type != WorkItemType.Feature)
            return Error.Invalid($"{Ref} is a bug; only features belong to feature sets.");
        if (Status is WorkItemStatus.Completed or WorkItemStatus.Rejected or WorkItemStatus.Cancelled)
            return Error.Conflict($"\"{Title}\" is {Status}; its feature set no longer changes.");
        FeatureSetId = featureSetId;
        return Result.Ok();
    }

    /// <summary>
    /// Stakeholders set the feature's priority (1 is first). Kept in the database; an external tracker follows it
    /// through the PriorityChanged event when one is connected.
    /// </summary>
    public Result SetPriority(Guid by, int? priority, ProjectSettings settings)
    {
        if (!IsPlannable)
            return Error.Conflict($"\"{Title}\" is not ready to plan: only analyzed, confirmed features are prioritized (it is {Status}).");
        if (priority is < 1)
            return Error.Invalid("A priority is 1 or more; 1 comes first.");
        if (priority == Priority)
            return Result.Ok();

        var old = Priority;
        Priority = priority;
        Raise(new PriorityChanged(Id, ProjectId, old, priority, by));
        return Result.Ok();
    }

    // ---- Design ----

    /// <summary>
    /// Records the result of /design: the developer's approach and the ordered task list for /build, replacing any
    /// earlier design. Moves the feature into design. When the project reviews designs before build, or the feature
    /// touches the core system, or an agent designed it for the vision, a review is asked for. Needs approvals and tasks loaded.
    /// </summary>
    public Result<DesignOutcome> SaveDesign(Guid by, string approach, IReadOnlyList<string> tasks, ProjectSettings settings, DateTime now, bool byAgent = false)
    {
        if (Type != WorkItemType.Feature)
            return Error.Conflict("Only features are designed this way.");
        if (Status == WorkItemStatus.Analyzed && QueuedJob(settings) != DesignJob)
            return Error.Conflict($"\"{Title}\" is not ready to design: its analysis waits for confirmation, or for the decision whether it touches the core system.");
        if (Status is not (WorkItemStatus.Analyzed or WorkItemStatus.InDesign))
            return Error.Conflict($"Only analyzed features are designed; this one is {Status}.");
        if (IsClaimedAt(now) && ClaimedById != by)
            return Error.Conflict("Another developer has claimed this feature.");
        if (string.IsNullOrWhiteSpace(approach))
            return Error.Invalid("Describe the technical approach.");
        if (tasks.Count == 0 || tasks.Any(string.IsNullOrWhiteSpace))
            return Error.Invalid("Give the ordered task list for /build, one task per line, none empty.");

        if (Status == WorkItemStatus.Analyzed)
        {
            var moved = ChangeStatus(WorkItemStatus.InDesign, by);
            if (!moved.IsSuccess)
                return moved.Error;
        }

        _tasks.Clear();
        var order = 0;
        foreach (var task in tasks)
            _tasks.Add(new WorkItemTask(Id, ++order, task.Trim()));

        DesignApproach = approach.Trim();
        DesignedById = by;
        DesignedAt = now;
        ClearClaim();

        var reviewRequired = settings.DesignReviewBeforeBuild || TouchesCoreSystem || (byAgent && VisionId is not null);
        if (reviewRequired)
        {
            var seniorRole = BuiltInRoles.All.Single(r => r.Name == BuiltInRoles.SeniorDeveloper).Id;
            _approvals.Add(new WorkItemApproval(Id, ApprovalStage.DesignReview, ApprovalRound, personId: null, roleId: seniorRole));
            Raise(new DesignReviewRequested(Id, ProjectId, by, TouchesCoreSystem));
        }
        return new DesignOutcome(Status, tasks.Count, reviewRequired);
    }

    /// <summary>
    /// The project reviews every design, and a design touching the core system is always reviewed. A design that an agent
    /// made for the vision is too: its review was requested when it was saved. Needs approvals loaded.
    /// </summary>
    public bool DesignReviewRequired(ProjectSettings settings) =>
        settings.DesignReviewBeforeBuild || TouchesCoreSystem || (VisionId is not null && DesignedAt is not null && LatestDesignReview() is not null);

    /// <summary>Where the latest design stands. Needs approvals loaded.</summary>
    public DesignState DesignState(ProjectSettings settings)
    {
        if (DesignedAt is null)
            return WorkItems.DesignState.NotDesigned;
        if (!DesignReviewRequired(settings))
            return WorkItems.DesignState.Ready;
        var review = LatestDesignReview();
        return review?.Decision switch
        {
            ApprovalDecision.Approved => WorkItems.DesignState.Ready,
            ApprovalDecision.Rejected => WorkItems.DesignState.ChangesRequested,
            _ => WorkItems.DesignState.WaitingForReview,
        };
    }

    /// <summary>
    /// A senior developer approves the design, or asks for changes with a reason (the designer then saves a new
    /// design). When self-approval is blocked, the designer cannot review their own design. Needs approvals loaded.
    /// </summary>
    public Result ReviewDesign(Approver reviewer, ApprovalDecision decision, string? reason, ProjectSettings settings, DateTime now)
    {
        if (Status != WorkItemStatus.InDesign || DesignedAt is null)
            return Error.Conflict($"There is no design to review; the feature is {Status}.");
        var review = LatestDesignReview();
        if (review is null || review.Decision != ApprovalDecision.Pending)
            return Error.Conflict(review is null ? "This design needs no review." : "This design was already reviewed. A new design is reviewed again.");
        if (!review.CanBeDecidedBy(reviewer))
            return Error.Denied("Designs are reviewed by a senior developer.");
        if (reviewer.PersonId == DesignedById)
            return Error.Denied("Another senior developer reviews this design; you designed it.");
        if (decision == ApprovalDecision.Pending)
            return Error.Invalid("A review approves the design or asks for changes.");
        if (decision == ApprovalDecision.Rejected && string.IsNullOrWhiteSpace(reason))
            return Error.Invalid("Say what should change in the design.");

        review.Decide(reviewer.PersonId, decision, reason, now);
        Raise(new DesignReviewed(Id, ProjectId, reviewer.PersonId, DesignedById!.Value, decision, review.Reason));
        return Result.Ok();
    }

    /// <summary>The review request made for the latest design (made when it was saved).</summary>
    private WorkItemApproval? LatestDesignReview() =>
        _approvals.Where(a => a.Stage == ApprovalStage.DesignReview && a.CreatedAt >= DesignedAt)
            .OrderByDescending(a => a.CreatedAt)
            .FirstOrDefault()
        // Not saved yet (the same command): CreatedAt is still unset.
        ?? _approvals.LastOrDefault(a => a.Stage == ApprovalStage.DesignReview && a.CreatedAt == default);

    // ---- Bugs ----

    /// <summary>What a developer found while assessing a bug: the cause, in their words.</summary>
    public string? BugAssessment { get; private set; }

    /// <summary>What the fix changed, for whoever tests it.</summary>
    public string? BugFixSummary { get; private set; }

    /// <summary>An open question to the reporter. While it is open, the bug waits: no developer job is queued.</summary>
    public string? ReporterQuestion { get; private set; }
    public Guid? ReporterQuestionById { get; private set; }
    public DateTime? ReporterQuestionAt { get; private set; }

    public bool IsWaitingForReporter => ReporterQuestion is not null;

    /// <summary>
    /// A developer asks the reporter something only they know (steps, data, what they expected), while assessing or
    /// fixing. The claim is released and the bug waits until the reporter answers. One open question at a time.
    /// </summary>
    public Result AskReporter(Guid by, string question, DateTime now)
    {
        if (Type != WorkItemType.Bug)
            return Error.Conflict("Only a bug's reporter is asked this way; for a feature, request clarification.");
        if (Status is not (WorkItemStatus.Assessing or WorkItemStatus.Fixing))
            return Error.Conflict($"Ask while assessing or fixing the bug; it is {Status}.");
        if (IsClaimedAt(now) && ClaimedById != by)
            return Error.Conflict("Another developer is working on this bug; they ask the reporter.");
        if (IsWaitingForReporter)
            return Error.Conflict($"A question to the reporter is still open: \"{ReporterQuestion}\". Wait for the answer, " +
                "or add to it with add_comment.");
        if (by == AuthorId)
            return Error.Invalid("You reported this bug yourself: update the report with save_bug_report instead.");
        if (string.IsNullOrWhiteSpace(question))
            return Error.Invalid("Write the question.");

        ReporterQuestion = question.Trim();
        ReporterQuestionById = by;
        ReporterQuestionAt = now;
        _comments.Add(new WorkItemComment(Id, CommentSource.Person, by, $"Question for the reporter: {ReporterQuestion}"));
        ClearClaim();
        Raise(new BugQuestionAsked(Id, ProjectId, by, ReporterQuestion));
        return Result.Ok();
    }

    /// <summary>
    /// The reporter answers the open question, and the bug is back in the queue. A developer may answer for them (for
    /// example after a call) or withdraw the question; the answer then says so.
    /// </summary>
    public Result AnswerReporterQuestion(Guid by, bool byDeveloper, string answer)
    {
        if (!IsWaitingForReporter)
            return Error.Conflict("No question to the reporter is open on this bug.");
        if (by != AuthorId && !byDeveloper)
            return Error.Denied("The reporter answers, or a developer for them.");
        if (string.IsNullOrWhiteSpace(answer))
            return Error.Invalid("Write the answer.");

        var askedBy = ReporterQuestionById!.Value;
        var text = answer.Trim();
        _comments.Add(new WorkItemComment(Id, CommentSource.Person, by,
            by == AuthorId ? $"Answer from the reporter: {text}" : $"Answer for the reporter: {text}"));
        ReporterQuestion = null;
        ReporterQuestionById = null;
        ReporterQuestionAt = null;
        Raise(new BugQuestionAnswered(Id, ProjectId, by, askedBy, text));
        return Result.Ok();
    }

    /// <summary>
    /// Saves a new version of the bug report, for example evidence found later. The reporter or a developer, until the
    /// bug is verified or cancelled. Needs the latest document loaded.
    /// </summary>
    public Result<int> SaveBugReport(Guid by, bool byDeveloper, string report)
    {
        if (Type != WorkItemType.Bug)
            return Error.Conflict("Only bugs have a bug report.");
        if (by != AuthorId && !byDeveloper)
            return Error.Denied("The reporter or a developer updates the bug report.");
        if (WorkItemTransitions.IsTerminal(Type, Status))
            return Error.Conflict($"The bug is {Status}.");
        if (string.IsNullOrWhiteSpace(report))
            return Error.Invalid("The report is empty.");
        AddVersion(report, by);
        return _documents.Max(d => d.Version);
    }

    /// <summary>
    /// Records the assessment of a bug: its cause, the classes involved, the severity confirmed, and the core likelihood,
    /// judged against the same cutoffs as features (a likely core change notifies the people marked for it). Bug fixes
    /// need no approval; schema changes they need still go through DBA sign-off when the project requires it.
    /// Moves the bug to fixing. Needs classes loaded.
    /// </summary>
    public Result<CoreOutcome> AssessBug(
        Guid by, string cause, Severity severity, Guid? ownerClassId, IReadOnlyList<Guid> touchedClassIds,
        IReadOnlyList<Schema.SchemaImpact> schemaChangeImpacts, double coreLikelihood, string coreReasons,
        ProjectSettings settings, DateTime now)
    {
        if (Type != WorkItemType.Bug)
            return Error.Conflict("Only bugs are assessed this way.");
        if (Status != WorkItemStatus.Assessing)
            return Error.Conflict($"Claim the bug to assess it; it is {Status}.");
        if (IsWaitingForReporter)
            return Error.Conflict("The bug waits for the reporter's answer. Record it with answer_reporter_question first.");
        if (IsClaimedAt(now) && ClaimedById != by)
            return Error.Conflict("Another developer is assessing this bug.");
        if (string.IsNullOrWhiteSpace(cause))
            return Error.Invalid("Describe the cause, as far as it is known.");
        if (ownerClassId is { } owner && !touchedClassIds.Contains(owner))
            return Error.Invalid("The owner must be one of the touched classes.");
        if (coreLikelihood is < 0 or > 1)
            return Error.Invalid("The core likelihood is a number from 0 to 1.");
        if (string.IsNullOrWhiteSpace(coreReasons))
            return Error.Invalid("Give the reasons for the core likelihood.");

        BugAssessment = cause.Trim();
        Severity = severity;
        OwnerClassId = ownerClassId;
        _classes.Clear();
        foreach (var classId in touchedClassIds.Distinct())
            _classes.Add(new WorkItemClass(Id, classId));
        SchemaImpact = schemaChangeImpacts.Count == 0 ? Schema.SchemaImpact.None : schemaChangeImpacts.Max();

        AnalyzedById = by;
        AnalyzedAt = now;
        var core = AssessCore(coreLikelihood, coreReasons.Trim(), settings);

        var moved = ChangeStatus(WorkItemStatus.Fixing, by);
        return moved.IsSuccess ? core : moved.Error;
    }

    /// <summary>The fix is in: hand the bug over for testing, with what changed. The claim is released.</summary>
    public Result FinishFix(Guid by, string summary, DateTime now)
    {
        if (Status != WorkItemStatus.Fixing)
            return Error.Conflict($"Only a bug being fixed is handed over for testing; this one is {Status}.");
        if (IsWaitingForReporter)
            return Error.Conflict("The bug waits for the reporter's answer. Record it with answer_reporter_question first.");
        if (IsClaimedAt(now) && ClaimedById != by)
            return Error.Conflict("Another developer is fixing this bug.");
        if (string.IsNullOrWhiteSpace(summary))
            return Error.Invalid("Say what the fix changed, for whoever tests it.");

        BugFixSummary = summary.Trim();
        ClearClaim();
        return ChangeStatus(WorkItemStatus.Testing, by);
    }

    /// <summary>
    /// The verdict after testing: verified (the bug is gone), partial (better but not gone) or failed. The reporter or a
    /// developer. Partial and failed go back to assessment; the notes say what is still wrong.
    /// </summary>
    public Result BugVerdict(Guid by, bool byDeveloper, WorkItemStatus verdict, string? notes, DateTime now)
    {
        if (Status != WorkItemStatus.Testing)
            return Error.Conflict($"Only a bug in testing gets a verdict; this one is {Status}.");
        if (verdict is not (WorkItemStatus.Verified or WorkItemStatus.Partial or WorkItemStatus.Failed))
            return Error.Invalid("The verdict is verified, partial or failed.");
        if (by != AuthorId && !byDeveloper)
            return Error.Denied("The reporter or a developer gives the verdict.");
        if (verdict != WorkItemStatus.Verified && string.IsNullOrWhiteSpace(notes))
            return Error.Invalid("Say what is still wrong.");

        if (!string.IsNullOrWhiteSpace(notes))
            _comments.Add(new WorkItemComment(Id, CommentSource.Person, by, $"Test verdict {verdict}: {notes.Trim()}"));
        if (verdict == WorkItemStatus.Verified)
        {
            CompletedById = by;
            CompletedAt = now;
        }
        return ChangeStatus(verdict, by);
    }

    // ---- Build, review, completion ----

    /// <summary>Records progress on one task of the build. Needs tasks loaded.</summary>
    public Result UpdateTask(Guid by, Guid taskId, WorkItemTaskStatus status, DateTime now)
    {
        if (Status != WorkItemStatus.InBuild)
            return Error.Conflict($"Tasks are worked on during build; the feature is {Status}.");
        if (IsClaimedAt(now) && ClaimedById != by)
            return Error.Conflict("Another developer is building this feature.");
        var task = _tasks.SingleOrDefault(t => t.Id == taskId);
        if (task is null)
            return Error.NotFound($"No task {taskId} on this feature.");

        task.SetStatus(status, now);
        return Result.Ok();
    }

    /// <summary>Adds a task found during build, after the others. Needs tasks loaded.</summary>
    public Result<Guid> AddTask(Guid by, string title, DateTime now)
    {
        if (Status != WorkItemStatus.InBuild)
            return Error.Conflict($"Tasks are added during build; the feature is {Status}.");
        if (IsClaimedAt(now) && ClaimedById != by)
            return Error.Conflict("Another developer is building this feature.");
        if (string.IsNullOrWhiteSpace(title))
            return Error.Invalid("The task needs a title.");

        var task = new WorkItemTask(Id, (_tasks.Count == 0 ? 0 : _tasks.Max(t => t.Order)) + 1, title.Trim());
        _tasks.Add(task);
        return task.Id;
    }

    /// <summary>
    /// Sends the built code for review by a fresh agent, when the project reviews code before completion. Every task
    /// must be done or skipped, and the builder says how the code differs from the design. Needs tasks and approvals loaded.
    /// </summary>
    public Result SubmitForReview(Guid by, string summary, string asBuilt, ProjectSettings settings, DateTime now, string? featureFile = null)
    {
        if (!settings.CodeReviewBeforeCompletion)
            return Error.Conflict("This project does not review code before completion: confirm completion instead.");
        if (Status != WorkItemStatus.InBuild)
            return Error.Conflict($"Only a feature in build is sent for review; this one is {Status}.");
        if (OpenTasks() is { Count: > 0 } open)
            return Error.Invalid($"Finish or skip every task first. Open: {string.Join("; ", open.Select(t => $"{t.Order}. {t.Title}"))}.");
        if (string.IsNullOrWhiteSpace(asBuilt))
            return Error.Invalid(AsBuiltMissing);

        var moved = ChangeStatus(WorkItemStatus.InReview, by);
        if (!moved.IsSuccess)
            return moved;

        var developerRole = BuiltInRoles.All.Single(r => r.Name == BuiltInRoles.Developer).Id;
        _approvals.Add(new WorkItemApproval(Id, ApprovalStage.CodeReview, ApprovalRound, personId: null, roleId: developerRole));
        SubmittedForReviewById = by;
        SubmittedForReviewAt = now;
        ReviewSummary = string.IsNullOrWhiteSpace(summary) ? null : summary.Trim();
        AsBuilt = asBuilt.Trim();
        ForgetResultApproval();
        if (!string.IsNullOrWhiteSpace(featureFile))
            AddVersion(featureFile, by);
        ClearClaim();
        Raise(new CodeReviewRequested(Id, ProjectId, by, string.IsNullOrWhiteSpace(summary) ? null : summary.Trim()));
        return Result.Ok();
    }

    /// <summary>Where the code review of the latest submission stands. Needs approvals loaded.</summary>
    public CodeReviewState CodeReviewState(ProjectSettings settings)
    {
        if (!settings.CodeReviewBeforeCompletion)
            return WorkItems.CodeReviewState.NotRequired;
        var review = LatestCodeReview();
        return review?.Decision switch
        {
            null => WorkItems.CodeReviewState.NotRequested,
            ApprovalDecision.Approved => WorkItems.CodeReviewState.Passed,
            ApprovalDecision.Rejected => WorkItems.CodeReviewState.ChangesRequested,
            _ => WorkItems.CodeReviewState.Pending,
        };
    }

    /// <summary>
    /// Records the verdict of /review: pass, or changes requested (with a reason), which sends the feature back to build.
    /// The findings themselves are recorded as comments. The builder does not review their own code, except when
    /// <paramref name="builderMayReview"/>: nobody else in the project can review it, so a fresh agent does it for them.
    /// Needs approvals loaded.
    /// </summary>
    public Result RecordReviewVerdict(Guid reviewer, bool passed, string? reason, ProjectSettings settings, DateTime now,
        bool builderMayReview = false)
    {
        if (Status != WorkItemStatus.InReview)
            return Error.Conflict($"There is no code to review; the feature is {Status}.");
        var review = LatestCodeReview();
        if (review is null || review.Decision != ApprovalDecision.Pending)
            return Error.Conflict("This submission was already reviewed.");
        if (reviewer == SubmittedForReviewById && !builderMayReview)
            return Error.Denied(BuilderReviewDenied);
        if (!passed && string.IsNullOrWhiteSpace(reason))
            return Error.Invalid("Say what must change.");

        review.Decide(reviewer, passed ? ApprovalDecision.Approved : ApprovalDecision.Rejected, reason, now);
        ClearClaim();
        Raise(new CodeReviewed(Id, ProjectId, reviewer, SubmittedForReviewById!.Value, passed, review.Reason));
        return passed ? Result.Ok() : ChangeStatus(WorkItemStatus.InBuild, reviewer);
    }

    /// <summary>
    /// Sends code that passed its review back to build, because it does not work together with the code it must join:
    /// it conflicts, or the tests fail. It counts as a review that asked for changes. Needs approvals loaded.
    /// </summary>
    public Result ReturnToBuild(Guid by, string reason, ProjectSettings settings, DateTime now)
    {
        if (Status != WorkItemStatus.InReview || CodeReviewState(settings) != WorkItems.CodeReviewState.Passed)
            return Error.Conflict("Only a feature whose code review passed is sent back to build this way.");
        if (string.IsNullOrWhiteSpace(reason))
            return Error.Invalid("Say what must change.");
        var review = LatestCodeReview()!;
        review.Decide(by, ApprovalDecision.Rejected, reason, now);
        ForgetResultApproval();
        ClearClaim();
        Raise(new CodeReviewed(Id, ProjectId, by, SubmittedForReviewById!.Value, false, review.Reason));
        return ChangeStatus(WorkItemStatus.InBuild, by);
    }

    /// <summary>
    /// A developer confirms the feature is done: the review passed (when the project requires one) or every task is done.
    /// The feature file's final content is archived as the last document version, and the file leaves the source tree.
    /// The record of the build that was reviewed stays, unless <paramref name="asBuilt"/> replaces it. A build that was not
    /// submitted for a review has none yet, so it is required then. Needs tasks, approvals and the latest document loaded.
    /// </summary>
    public Result Complete(Guid by, string finalContent, string? asBuilt, ProjectSettings settings, DateTime now)
    {
        if (Type != WorkItemType.Feature)
            return Error.Conflict("Only features are completed this way.");
        var reviewState = CodeReviewState(settings);
        if (reviewState == WorkItems.CodeReviewState.NotRequired)
        {
            // In review: it was sent for review while the project still reviewed code, and the gate was turned off since.
            if (Status is not (WorkItemStatus.InBuild or WorkItemStatus.InReview))
                return Error.Conflict($"Only a feature in build or review is completed; this one is {Status}.");
            if (OpenTasks() is { Count: > 0 } open)
                return Error.Invalid($"Finish or skip every task first. Open: {string.Join("; ", open.Select(t => $"{t.Order}. {t.Title}"))}.");
        }
        else if (Status != WorkItemStatus.InReview || reviewState != WorkItems.CodeReviewState.Passed)
        {
            return Error.Conflict("This project reviews code before completion: the review must pass first.");
        }
        if (string.IsNullOrWhiteSpace(finalContent))
            return Error.Invalid("Send the feature file's final content; it is archived when the file leaves the repo.");
        // In build, a record on the feature is of an earlier submission that went back to build.
        if (string.IsNullOrWhiteSpace(asBuilt) && (AsBuilt is null || Status == WorkItemStatus.InBuild))
            return Error.Invalid(AsBuiltMissing);

        AddVersion(finalContent, by);
        _documents.MaxBy(d => d.Version)!.MarkFinal();

        var moved = ChangeStatus(WorkItemStatus.Completed, by);
        if (!moved.IsSuccess)
            return moved;
        FeatureFilePath = null;
        if (!string.IsNullOrWhiteSpace(asBuilt))
            AsBuilt = asBuilt.Trim();
        CompletedById = by;
        CompletedAt = now;
        ClearClaim();
        return Result.Ok();
    }

    /// <summary>A feature that the codebase has already and the toolkit did not know: recorded as completed.</summary>
    /// <remarks>
    /// No StatusChanged event: it is history, not news. A sync of many features must not send a message for each, and
    /// must not create items in the tracker they came from.
    /// </remarks>
    public static Result<WorkItem> RecordDelivered(
        Guid projectId, Guid by, string title, string description, Delivery delivery, Guid? featureSetId, DateTime now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        var item = new WorkItem
        {
            ProjectId = projectId,
            Type = WorkItemType.Feature,
            AuthorId = by,
            Title = title.Trim(),
            Description = description.Trim(),
            Status = WorkItemStatus.Completed,
        };
        if (item.ApplyDelivery(by, delivery, featureSetId, now) is { IsSuccess: false } refused)
            return refused.Error;
        item._statusHistory.Add(new WorkItemStatusHistory(item.Id, from: null, item.Status, by));
        return item;
    }

    /// <summary>
    /// The code of a feature the toolkit knows was built outside it: completed from any status before its build starts
    /// here. This steps over the approval, design and review, so it is not one of the normal moves in
    /// <see cref="WorkItemTransitions"/>. Needs classes and the latest document loaded.
    /// </summary>
    public Result DeliverOutside(Guid by, Delivery delivery, Guid? featureSetId, DateTime now)
    {
        if (Type != WorkItemType.Feature)
            return Error.Conflict("Only features are recorded as delivered. For a bug that is fixed, use /fix-bug.");
        if (Status is WorkItemStatus.InBuild or WorkItemStatus.InReview)
            return Error.Conflict($"\"{Title}\" is {Status}: its build runs here, so complete it with /build.");
        if (WorkItemTransitions.IsTerminal(Type, Status))
            return Error.Conflict($"\"{Title}\" is {Status} already.");
        if (IsClaimedAt(now) && ClaimedById != by)
            return Error.Conflict("Another developer has claimed this feature.");
        if (ApplyDelivery(by, delivery, featureSetId ?? FeatureSetId, now) is { IsSuccess: false } refused)
            return refused;

        var from = Status;
        Status = WorkItemStatus.Completed;
        _statusHistory.Add(new WorkItemStatusHistory(Id, from, Status, by));
        Raise(new StatusChanged(Id, ProjectId, from, Status, by));
        return Result.Ok();
    }

    private Result ApplyDelivery(Guid by, Delivery delivery, Guid? featureSetId, DateTime now)
    {
        if (delivery.At > now)
            return Error.Invalid("The delivery date is in the future. Give the date the pull request was merged, or of the commit.");
        DeliveredIn = delivery.Source.Trim();
        AddVersion(delivery.Content, by);
        _documents.MaxBy(d => d.Version)!.MarkFinal();
        OwnerClassId = delivery.OwnerClassId ?? OwnerClassId;
        foreach (var id in delivery.ClassIds.Where(id => _classes.All(c => c.ClassProfileId != id)))
            _classes.Add(new WorkItemClass(Id, id));
        FeatureSetId = featureSetId;
        FeatureFilePath = null;
        CompletedById = by;
        CompletedAt = delivery.At;
        ClearClaim();
        return Result.Ok();
    }

    private List<WorkItemTask> OpenTasks() =>
        _tasks.Where(t => t.Status is not (WorkItemTaskStatus.Done or WorkItemTaskStatus.Skipped)).OrderBy(t => t.Order).ToList();

    /// <summary>How many code reviews asked for changes since a human last gave the feature to agents. Needs approvals loaded.</summary>
    public int RejectedCodeReviews =>
        _approvals.Count(a => a.Stage == ApprovalStage.CodeReview && a.Decision == ApprovalDecision.Rejected
            && (GivenToAgentsAt == null || a.DecidedAt > GivenToAgentsAt));

    /// <summary>
    /// Agents failed the code review too often: the build goes to a human, and agents no longer claim it.
    /// Needs approvals loaded.
    /// </summary>
    public bool IsEscalatedFromAgents(ProjectSettings settings) => RejectedCodeReviews >= settings.AgentsMaxReviewRounds;

    /// <summary>
    /// The build is done and nothing else stands before completion: the review passed, or no review is needed and every
    /// task is done. Needs approvals and tasks loaded.
    /// </summary>
    public bool IsReadyToConfirm(ProjectSettings settings) => CodeReviewState(settings) switch
    {
        Domain.WorkItems.CodeReviewState.Passed => Status == WorkItemStatus.InReview,
        Domain.WorkItems.CodeReviewState.NotRequired => Status is WorkItemStatus.InBuild or WorkItemStatus.InReview && _tasks.Count > 0
            && _tasks.All(t => t.Status is WorkItemTaskStatus.Done or WorkItemTaskStatus.Skipped),
        _ => false,
    };

    private WorkItemApproval? LatestCodeReview() =>
        SubmittedForReviewAt is null ? null
        : _approvals.Where(a => a.Stage == ApprovalStage.CodeReview && (a.CreatedAt >= SubmittedForReviewAt || a.CreatedAt == default))
            .OrderByDescending(a => a.CreatedAt == default ? DateTime.MaxValue : a.CreatedAt)
            .FirstOrDefault();

    // ---- Analysis ----

    /// <summary>
    /// Records the result of /analyze, replacing any earlier analysis: requirements, the classes touched and the
    /// owner, dependencies, difficulty, the schema impact (the largest of the proposed changes) and the core system
    /// assessment. When the project wants analysis results confirmed, the feature waits for a developer; otherwise
    /// it is analyzed at once. The proposed schema changes themselves are recorded by the caller.
    /// </summary>
    public Result<AnalysisOutcome> SaveAnalysis(Guid by, AnalysisInput input, ProjectSettings settings, DateTime now, bool byAgent = false)
    {
        if (Type != WorkItemType.Feature)
            return Error.Conflict("Only features are analyzed this way.");
        if (Status is not (WorkItemStatus.Accepted or WorkItemStatus.Analyzed))
            return Error.Conflict($"Only accepted or analyzed features are analyzed; this one is {Status}.");
        if (IsClaimedAt(now) && ClaimedById != by)
            return Error.Conflict("Another developer has claimed this feature.");
        if (!input.Requirements.Any(r => r.Kind == RequirementKind.Functional))
            return Error.Invalid("Record at least one functional requirement.");
        if (input.Requirements.Any(r => string.IsNullOrWhiteSpace(r.Text)))
            return Error.Invalid("A requirement has no text.");
        if (!input.TouchedClassIds.Contains(input.OwnerClassId))
            return Error.Invalid("The owner must be one of the touched classes.");
        if (input.CoreLikelihood is < 0 or > 1)
            return Error.Invalid("The core likelihood is a number from 0 to 1.");
        if (string.IsNullOrWhiteSpace(input.CoreReasons))
            return Error.Invalid("Give the reasons for the core likelihood, so the call can be audited.");
        if (input.DependsOn.Any(d => d.WorkItemId == Id))
            return Error.Invalid("A feature cannot depend on itself.");

        _requirements.Clear();
        var order = 0;
        foreach (var requirement in input.Requirements)
            _requirements.Add(new WorkItemRequirement(Id, requirement.Kind, ++order, requirement.Text.Trim()));

        _classes.Clear();
        foreach (var classId in input.TouchedClassIds.Distinct())
            _classes.Add(new WorkItemClass(Id, classId));
        OwnerClassId = input.OwnerClassId;

        _dependencies.Clear();
        foreach (var dependency in input.DependsOn.DistinctBy(d => d.WorkItemId))
            _dependencies.Add(new WorkItemDependency(Id, dependency.WorkItemId, dependency.Reason));

        Difficulty = input.Difficulty;
        SchemaImpact = input.SchemaChangeImpacts.Count == 0 ? Schema.SchemaImpact.None : input.SchemaChangeImpacts.Max();

        AnalyzedById = by;
        AnalyzedAt = now;
        var core = AssessCore(input.CoreLikelihood, input.CoreReasons.Trim(), settings);
        // An unsure estimate the developer already decided in the conversation needs no separate confirmation.
        if (core == CoreOutcome.NeedsConfirmation && input.TouchesCoreSystem is { } decided)
        {
            SetCore(decided, by);
            core = decided ? CoreOutcome.Flagged : CoreOutcome.Cleared;
        }

        IsStale = false;
        ReanalysisRequested = false;
        ForgetPanelSubject(ReviewGate.Analysis);
        ClearClaim();

        // An unsure core estimate is decided by a developer as part of the confirmation, even when the project does
        // not ask to confirm analyses: one step, not two. An agent's work for the vision passes every gate.
        if (settings.ConfirmAnalysisResults || CoreNeedsConfirmation || (byAgent && VisionId is not null))
        {
            AnalysisAwaitingConfirmation = true;
            return new AnalysisOutcome(Status, SchemaImpact.Value, core, AwaitingConfirmation: true);
        }

        AnalysisAwaitingConfirmation = false;
        if (Status == WorkItemStatus.Accepted)
        {
            var moved = ChangeStatus(WorkItemStatus.Analyzed, by);
            if (!moved.IsSuccess)
                return moved.Error;
        }
        return new AnalysisOutcome(Status, SchemaImpact.Value, core, AwaitingConfirmation: false);
    }

    /// <summary>
    /// A developer confirms a saved analysis (its schema changes and owner). When the core likelihood fell between
    /// the cutoffs, they also decide whether the feature touches the core system.
    /// </summary>
    public Result ConfirmAnalysis(Guid by, bool? touchesCoreSystem)
    {
        if (!AnalysisAwaitingConfirmation)
            return Error.Conflict("No analysis is waiting for confirmation.");
        if (CoreNeedsConfirmation && touchesCoreSystem is null)
            return Error.Invalid(Invariant($"The core likelihood ({CoreLikelihood:0.##}) is between the cutoffs: decide whether the feature touches the core system."));

        if (touchesCoreSystem is { } touches)
            SetCore(touches, by);
        AnalysisAwaitingConfirmation = false;
        return Status == WorkItemStatus.Accepted ? ChangeStatus(WorkItemStatus.Analyzed, by) : Result.Ok();
    }

    /// <summary>Developers can change the core flag at any time; the score and reasons are kept for audit.</summary>
    public Result OverrideCoreFlag(Guid by, bool touchesCoreSystem, string reason)
    {
        if (WorkItemTransitions.IsTerminal(Type, Status))
            return Error.Conflict($"The {TypeName} is {Status}.");
        if (string.IsNullOrWhiteSpace(reason))
            return Error.Invalid("Say why the core flag is set this way.");

        SetCore(touchesCoreSystem, by);
        _comments.Add(new WorkItemComment(Id, CommentSource.Person, by,
            $"Core system flag set to {(touchesCoreSystem ? "yes" : "no")}: {reason.Trim()}"));
        return Result.Ok();
    }

    /// <summary>
    /// Records findings from a fresh-context check (/criticize on the analysis, later /review on the code) as
    /// comments with a severity and a reference to their evidence. Findings never change the analysis; a developer
    /// decides whether to analyze again or dismiss them.
    /// </summary>
    public Result<IReadOnlyList<Guid>> RecordFindings(Guid by, CommentSource source, IReadOnlyList<FindingInput> findings)
    {
        if (source is not (CommentSource.Criticize or CommentSource.Review))
            return Error.Invalid("Findings come from /criticize or /review.");
        if (source == CommentSource.Criticize && AnalyzedAt is null)
            return Error.Conflict("There is no analysis to criticize yet.");
        if (findings.Count == 0)
            return Error.Invalid("Record at least one finding, or none at all.");
        if (findings.Any(f => string.IsNullOrWhiteSpace(f.Text) || string.IsNullOrWhiteSpace(f.Evidence)))
            return Error.Invalid("Every finding needs its text and a reference to its evidence.");

        var ids = new List<Guid>();
        foreach (var finding in findings)
        {
            var comment = new WorkItemComment(Id, source, by, finding.Text.Trim(), finding.Severity, finding.Evidence.Trim());
            _comments.Add(comment);
            ids.Add(comment.Id);
        }
        return ids;
    }

    /// <summary>
    /// A developer dismisses a finding they do not act on. The reason is added to the thread, so the decision is
    /// on record next to the finding. Needs the comments loaded.
    /// </summary>
    /// <summary>
    /// Closes a finding: dismissed (the developer decided not to act on it) or fixed (the change was made). Either way
    /// it no longer counts as open, and the reason is added to the thread.
    /// </summary>
    public Result DismissFinding(Guid by, Guid findingId, string reason, bool fixedIt = false)
    {
        var finding = _comments.SingleOrDefault(c => c.Id == findingId);
        if (finding is null || !finding.IsFinding)
            return Error.NotFound($"No finding {findingId} on this {TypeName}.");
        if (finding.IsDismissed)
            return Error.Conflict("That finding is already closed.");
        if (string.IsNullOrWhiteSpace(reason))
            return Error.Invalid(fixedIt ? "Say what was changed to fix the finding." : "Say why the finding is dismissed.");

        finding.Dismiss();
        _comments.Add(new WorkItemComment(Id, CommentSource.Person, by,
            $"{(fixedIt ? "Fixed" : "Dismissed")} finding \"{Shorten(finding.Body)}\": {reason.Trim()}"));
        return Result.Ok();
    }

    private static string Shorten(string text) => text.Length <= 80 ? text : text[..80] + "…";

    public Result<Guid> AddComment(Guid by, string body)
    {
        if (string.IsNullOrWhiteSpace(body))
            return Error.Invalid("The comment is empty.");
        var comment = new WorkItemComment(Id, CommentSource.Person, by, body.Trim());
        _comments.Add(comment);
        return comment.Id;
    }

    /// <summary>High: flagged, and the people marked for core features are told. Low: cleared. Between: a developer decides.</summary>
    private CoreOutcome AssessCore(double likelihood, string reasons, ProjectSettings settings)
    {
        CoreLikelihood = likelihood;
        CoreReasons = reasons;

        if (likelihood >= settings.CoreHighCutoff)
        {
            SetCore(true, AnalyzedById!.Value);
            return CoreOutcome.Flagged;
        }
        if (likelihood <= settings.CoreLowCutoff)
        {
            TouchesCoreSystem = false;
            CoreNeedsConfirmation = false;
            return CoreOutcome.Cleared;
        }
        CoreNeedsConfirmation = true;
        return CoreOutcome.NeedsConfirmation;
    }

    private void SetCore(bool touches, Guid by)
    {
        var wasFlagged = TouchesCoreSystem;
        TouchesCoreSystem = touches;
        CoreNeedsConfirmation = false;
        if (touches && !wasFlagged)
            Raise(new CoreFeatureFlagged(Id, ProjectId, CoreLikelihood, CoreReasons, by));
    }

    private string TypeName => Type.ToString().ToLowerInvariant();

    /// <summary>
    /// Makes a blocking rejection final. Only the author or a project owner can close a feature as rejected,
    /// and only while a rejection stands.
    /// </summary>
    public Result CloseAsRejected(Guid by, bool byProjectOwner, string reason)
    {
        if (by != AuthorId && !byProjectOwner)
            return Error.Denied("Only the author or a project owner can close a feature as rejected.");
        if (Status != WorkItemStatus.WaitingForApproval)
            return Error.Conflict($"The feature is {Status}, not waiting for approval.");
        if (!CurrentFeatureApprovals().Any(a => a.Decision == ApprovalDecision.Rejected))
            return Error.Conflict("No approver has rejected the feature in this round.");
        if (string.IsNullOrWhiteSpace(reason))
            return Error.Invalid("Give a reason for closing the feature as rejected.");

        RejectionReason = reason.Trim();
        return ChangeStatus(WorkItemStatus.Rejected, by);
    }

    private IEnumerable<WorkItemApproval> CurrentFeatureApprovals() =>
        _approvals.Where(a => a.Stage == ApprovalStage.Feature && a.Round == ApprovalRound);

    private bool MeetsApprovalRules(IReadOnlyList<WorkItemApproval> round, ProjectSettings settings)
    {
        if (round.Any(a => a.Decision == ApprovalDecision.Rejected))
            return false;

        // Every named approver approves; the minimum only matters when it was lowered after the feature was submitted.
        var approved = round.Count(a => a.Decision == ApprovalDecision.Approved);
        return approved == round.Count && approved >= Math.Min(settings.MinimumApprovals, round.Count);
    }

    /// <summary>
    /// Moves the item to a new status if the move is allowed for its type, and records it.
    /// Use-case methods (submit, approve, cancel…) build on this; it is the only way Status changes.
    /// </summary>
    public Result ChangeStatus(WorkItemStatus next, Guid changedById)
    {
        if (next == Status)
            return Error.Conflict($"The {Type.ToString().ToLowerInvariant()} is already {Status}.");
        if (!WorkItemTransitions.IsAllowed(Type, Status, next))
            return Error.Conflict($"A {Type.ToString().ToLowerInvariant()} cannot move from {Status} to {next}.");

        var from = Status;
        Status = next;
        _statusHistory.Add(new WorkItemStatusHistory(Id, from, next, changedById));
        Raise(new StatusChanged(Id, ProjectId, from, next, changedById));
        return Result.Ok();
    }
}
