using Fdd.Core.Settings;

namespace Fdd.Core.Domain.WorkItems;

/// <summary>FDD's six milestones for each feature, in order.</summary>
public enum FddMilestone
{
    /// <summary>The domain is understood: here, the feature was approved after the /new-feature interview.</summary>
    DomainWalkthrough,
    /// <summary>A design is saved (/design).</summary>
    Design,
    /// <summary>The design passed its review, or the project reviews no designs.</summary>
    DesignInspection,
    /// <summary>The code is built (/build) and went to its review, or completed.</summary>
    Code,
    /// <summary>The code passed its review, or the project reviews no code: the feature completed.</summary>
    CodeInspection,
    /// <summary>The feature is completed and part of the build.</summary>
    PromoteToBuild,
}

/// <summary>
/// One milestone of a feature. <see cref="Applies"/> is false for an inspection the project does not do (design review
/// or code review off): it then has no share in the percentage, and is reached together with the step it inspects.
/// </summary>
public sealed record MilestoneProgress(FddMilestone Milestone, int Weight, bool Reached, DateTime? ReachedAt, bool Applies = true);

/// <summary>
/// How far a feature is, measured the FDD way: each milestone weighs a fixed share of the work (domain walkthrough 1%,
/// design 40%, design inspection 3%, code 45%, code inspection 10%, promote to build 1%), and a feature is as far as
/// the milestones it reached. A milestone is reached or not; there is no partial credit, so the numbers mean the same
/// in every project. An inspection the project does not do (design or code review off) is left out, and the other
/// weights are scaled to 100%: with no reviews at all, a designed feature is 41 of 87, 47%.
/// </summary>
public static class FeatureProgress
{
    public static readonly IReadOnlyList<(FddMilestone Milestone, int Weight)> Weights =
    [
        (FddMilestone.DomainWalkthrough, 1),
        (FddMilestone.Design, 40),
        (FddMilestone.DesignInspection, 3),
        (FddMilestone.Code, 45),
        (FddMilestone.CodeInspection, 10),
        (FddMilestone.PromoteToBuild, 1),
    ];

    private static readonly HashSet<WorkItemStatus> Accepted =
    [
        WorkItemStatus.Accepted, WorkItemStatus.NeedsClarification, WorkItemStatus.Analyzed, WorkItemStatus.InDesign,
        WorkItemStatus.InBuild, WorkItemStatus.InReview, WorkItemStatus.Completed,
    ];

    private static readonly HashSet<WorkItemStatus> PastDesign = [WorkItemStatus.InBuild, WorkItemStatus.InReview, WorkItemStatus.Completed];

    /// <summary>The milestones of a feature. Needs the work item's approvals and tasks loaded.</summary>
    public static IReadOnlyList<MilestoneProgress> For(WorkItem item, ProjectSettings settings)
    {
        var status = item.Status;
        var completed = status == WorkItemStatus.Completed;
        var latestApproval = (ApprovalStage stage, DateTime? after) => item.Approvals
            .Where(a => a.Stage == stage && a.Decision == ApprovalDecision.Approved && (after is null || a.CreatedAt >= after))
            .Select(a => a.DecidedAt)
            .Max();

        var walkedThrough = Accepted.Contains(status);
        var designed = PastDesign.Contains(status) || (status == WorkItemStatus.InDesign && item.DesignedAt is not null);
        var inspected = PastDesign.Contains(status)
            || (status == WorkItemStatus.InDesign && item.DesignState(settings) == DesignState.Ready);
        // Code is done when it goes to review, or, with no review, when every task is done or skipped.
        var tasksFinished = item.Tasks.Count > 0 && item.Tasks.All(t => t.Status is WorkItemTaskStatus.Done or WorkItemTaskStatus.Skipped);
        var coded = status is WorkItemStatus.InReview or WorkItemStatus.Completed
            || (status == WorkItemStatus.InBuild && !settings.CodeReviewBeforeCompletion && tasksFinished);
        var codedAt = item.SubmittedForReviewAt ?? item.Tasks.Max(t => t.CompletedAt) ?? item.CompletedAt;
        var designReviewed = item.DesignReviewRequired(settings);
        var codeReviewed = settings.CodeReviewBeforeCompletion;
        // With a code review, the inspection is the review passing (completion only follows it); without, nothing to wait for.
        var codeInspected = codeReviewed
            ? completed || (status == WorkItemStatus.InReview && item.CodeReviewState(settings) == CodeReviewState.Passed)
            : coded;

        var reached = new Dictionary<FddMilestone, (bool Reached, DateTime? At)>
        {
            [FddMilestone.DomainWalkthrough] = (walkedThrough, walkedThrough
                ? item.Approvals.Where(a => a.Stage == ApprovalStage.Feature && a.Round == item.ApprovalRound && a.Decision == ApprovalDecision.Approved)
                    .Select(a => a.DecidedAt).Max()
                    // Accepted with no approval (approvals.minimum 0): the time it was accepted.
                    ?? item.StatusHistory.Where(h => h.To == WorkItemStatus.Accepted).Select(h => (DateTime?)h.CreatedAt).Max()
                : null),
            [FddMilestone.Design] = (designed, designed ? item.DesignedAt : null),
            [FddMilestone.DesignInspection] = (inspected, inspected ? latestApproval(ApprovalStage.DesignReview, item.DesignedAt) ?? item.DesignedAt : null),
            [FddMilestone.Code] = (coded, coded ? codedAt : null),
            [FddMilestone.CodeInspection] = (codeInspected, codeInspected
                ? (codeReviewed ? latestApproval(ApprovalStage.CodeReview, null) ?? item.CompletedAt : codedAt)
                : null),
            [FddMilestone.PromoteToBuild] = (completed, completed ? item.CompletedAt : null),
        };
        bool Applies(FddMilestone m) => m switch
        {
            FddMilestone.DesignInspection => designReviewed,
            FddMilestone.CodeInspection => codeReviewed,
            _ => true,
        };
        return Weights.Select(w => new MilestoneProgress(w.Milestone, w.Weight, reached[w.Milestone].Reached, reached[w.Milestone].At, Applies(w.Milestone))).ToList();
    }

    /// <summary>
    /// The share of the feature's work done, 0 to 100, over the milestones that apply. Rounded down, so 100 means done.
    /// </summary>
    public static int Percent(IEnumerable<MilestoneProgress> milestones)
    {
        var applying = milestones.Where(m => m.Applies).ToList();
        var total = applying.Sum(m => m.Weight);
        return total == 0 ? 0 : applying.Where(m => m.Reached).Sum(m => m.Weight) * 100 / total;
    }
}
