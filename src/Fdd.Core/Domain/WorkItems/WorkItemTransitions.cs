using static Fdd.Core.Domain.WorkItems.WorkItemStatus;

namespace Fdd.Core.Domain.WorkItems;

/// <summary>
/// The only place allowed status moves are defined. A hard rule: <see cref="WorkItem.ChangeStatus"/>
/// refuses anything not listed here.
/// </summary>
public static class WorkItemTransitions
{
    private static readonly Dictionary<WorkItemStatus, WorkItemStatus[]> Feature = new()
    {
        [Draft] = [WaitingForApproval, Cancelled],
        // Rejected is final only once the author or a project owner closes it as rejected.
        [WaitingForApproval] = [Accepted, Rejected, Cancelled],
        [Accepted] = [Analyzed, NeedsClarification, WaitingForApproval, Cancelled],
        [NeedsClarification] = [Accepted, WaitingForApproval, Cancelled],
        [Analyzed] = [InDesign, NeedsClarification, WaitingForApproval, Cancelled],
        // An update is allowed until build starts; after that a change is a new feature.
        [InDesign] = [InBuild, WaitingForApproval, Cancelled],
        // Straight to Completed when "code review before completion" is off.
        [InBuild] = [InReview, Completed, Cancelled],
        [InReview] = [InBuild, Completed, Cancelled],
        [Rejected] = [],
        [Completed] = [],
        [Cancelled] = [],
    };

    private static readonly Dictionary<WorkItemStatus, WorkItemStatus[]> Bug = new()
    {
        [Reported] = [Assessing, Cancelled],
        [Assessing] = [Fixing, Cancelled],
        [Fixing] = [Testing, Cancelled],
        [Testing] = [Verified, Partial, Failed, Cancelled],
        [Partial] = [Assessing, Cancelled],
        [Failed] = [Assessing, Cancelled],
        [Verified] = [],
        [Cancelled] = [],
    };

    /// <summary>Statuses in which a work item has ended, for either type.</summary>
    public static readonly IReadOnlyList<WorkItemStatus> FinishedStatuses = [Completed, Rejected, Cancelled, Verified];

    public static WorkItemStatus InitialStatus(WorkItemType type) => type switch
    {
        WorkItemType.Feature => Draft,
        WorkItemType.Bug => Reported,
        _ => throw new ArgumentOutOfRangeException(nameof(type)),
    };

    public static bool IsValidFor(WorkItemType type, WorkItemStatus status) => For(type).ContainsKey(status);

    public static bool IsAllowed(WorkItemType type, WorkItemStatus from, WorkItemStatus to) =>
        For(type).TryGetValue(from, out var next) && next.Contains(to);

    public static IReadOnlyList<WorkItemStatus> AllowedFrom(WorkItemType type, WorkItemStatus from) =>
        For(type).TryGetValue(from, out var next) ? next : [];

    public static bool IsTerminal(WorkItemType type, WorkItemStatus status) =>
        For(type).TryGetValue(status, out var next) && next.Length == 0;

    private static Dictionary<WorkItemStatus, WorkItemStatus[]> For(WorkItemType type) => type switch
    {
        WorkItemType.Feature => Feature,
        WorkItemType.Bug => Bug,
        _ => throw new ArgumentOutOfRangeException(nameof(type)),
    };
}
