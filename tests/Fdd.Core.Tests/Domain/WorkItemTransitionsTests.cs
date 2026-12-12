using Fdd.Core.Domain.WorkItems;
using static Fdd.Core.Domain.WorkItems.WorkItemStatus;

namespace Fdd.Core.Tests.Domain;

public sealed class WorkItemTransitionsTests
{
    [Fact]
    public void Feature_happy_path_is_allowed()
    {
        WorkItemStatus[] path = [Draft, WaitingForApproval, Accepted, Analyzed, InDesign, InBuild, InReview, Completed];

        for (var i = 0; i < path.Length - 1; i++)
            Assert.True(WorkItemTransitions.IsAllowed(WorkItemType.Feature, path[i], path[i + 1]), $"{path[i]} -> {path[i + 1]}");
    }

    [Fact]
    public void Bug_path_loops_back_to_assess_on_partial_or_failed()
    {
        Assert.True(WorkItemTransitions.IsAllowed(WorkItemType.Bug, Reported, Assessing));
        Assert.True(WorkItemTransitions.IsAllowed(WorkItemType.Bug, Testing, Partial));
        Assert.True(WorkItemTransitions.IsAllowed(WorkItemType.Bug, Partial, Assessing));
        Assert.True(WorkItemTransitions.IsAllowed(WorkItemType.Bug, Failed, Assessing));
    }

    [Theory]
    [InlineData(Draft, Accepted)]          // must go through approval
    [InlineData(InBuild, WaitingForApproval)] // after build starts, a change is a new feature
    [InlineData(Completed, InBuild)]       // completed is final
    [InlineData(Rejected, WaitingForApproval)]
    [InlineData(Draft, Reported)]          // bug status on a feature
    public void Feature_moves_that_are_refused(WorkItemStatus from, WorkItemStatus to) =>
        Assert.False(WorkItemTransitions.IsAllowed(WorkItemType.Feature, from, to));

    [Fact]
    public void Bug_fixes_skip_approval()
    {
        Assert.False(WorkItemTransitions.IsValidFor(WorkItemType.Bug, WaitingForApproval));
        Assert.Equal(Reported, WorkItemTransitions.InitialStatus(WorkItemType.Bug));
    }

    [Theory]
    [InlineData(WorkItemType.Feature)]
    [InlineData(WorkItemType.Bug)]
    public void Every_status_of_a_type_is_reachable_from_its_initial_status(WorkItemType type)
    {
        var start = WorkItemTransitions.InitialStatus(type);
        var seen = new HashSet<WorkItemStatus> { start };
        var queue = new Queue<WorkItemStatus>([start]);
        while (queue.TryDequeue(out var current))
            foreach (var next in WorkItemTransitions.AllowedFrom(type, current))
                if (seen.Add(next))
                    queue.Enqueue(next);

        var all = Enum.GetValues<WorkItemStatus>().Where(s => WorkItemTransitions.IsValidFor(type, s));
        Assert.All(all, s => Assert.Contains(s, seen));
    }

    [Theory]
    [InlineData(WorkItemType.Feature)]
    [InlineData(WorkItemType.Bug)]
    public void Every_move_targets_a_status_of_the_same_type(WorkItemType type)
    {
        var statuses = Enum.GetValues<WorkItemStatus>().Where(s => WorkItemTransitions.IsValidFor(type, s));
        foreach (var from in statuses)
            Assert.All(WorkItemTransitions.AllowedFrom(type, from), to => Assert.True(WorkItemTransitions.IsValidFor(type, to)));
    }

    [Fact]
    public void Every_status_belongs_to_at_least_one_type() =>
        Assert.All(Enum.GetValues<WorkItemStatus>(), s => Assert.True(
            WorkItemTransitions.IsValidFor(WorkItemType.Feature, s) || WorkItemTransitions.IsValidFor(WorkItemType.Bug, s)));
}
