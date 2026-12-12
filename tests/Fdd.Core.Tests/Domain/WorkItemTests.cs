using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Classes;
using Fdd.Core.Domain.Events;
using Fdd.Core.Domain.WorkItems;

namespace Fdd.Core.Tests.Domain;

public sealed class WorkItemTests
{
    private static readonly Guid Project = Guid.CreateVersion7();
    private static readonly Guid Author = Guid.CreateVersion7();

    [Fact]
    public void A_new_feature_starts_as_a_draft_with_its_first_history_row()
    {
        var feature = WorkItem.CreateFeature(Project, Author, "  Calculate the total of a sale ", "");

        Assert.Equal(WorkItemStatus.Draft, feature.Status);
        Assert.Equal("Calculate the total of a sale", feature.Title);
        var history = Assert.Single(feature.StatusHistory);
        Assert.Null(history.From);
        Assert.Equal(WorkItemStatus.Draft, history.To);
        Assert.IsType<StatusChanged>(Assert.Single(feature.DomainEvents));
    }

    [Fact]
    public void A_new_bug_starts_as_reported()
    {
        var bug = WorkItem.ReportBug(Project, Author, "Total is wrong for refunds", "", Severity.Critical);

        Assert.Equal(WorkItemType.Bug, bug.Type);
        Assert.Equal(WorkItemStatus.Reported, bug.Status);
        Assert.Equal(Severity.Critical, bug.Severity);
    }

    [Fact]
    public void A_title_is_required() =>
        Assert.ThrowsAny<ArgumentException>(() => WorkItem.CreateFeature(Project, Author, " ", ""));

    [Fact]
    public void An_allowed_move_changes_status_and_records_it()
    {
        var feature = WorkItem.CreateFeature(Project, Author, "Feature", "");
        feature.ClearDomainEvents();

        var result = feature.ChangeStatus(WorkItemStatus.WaitingForApproval, Author);

        Assert.True(result.IsSuccess);
        Assert.Equal(WorkItemStatus.WaitingForApproval, feature.Status);
        Assert.Equal(2, feature.StatusHistory.Count);
        var changed = Assert.IsType<StatusChanged>(Assert.Single(feature.DomainEvents));
        Assert.Equal(WorkItemStatus.Draft, changed.From);
    }

    [Fact]
    public void A_refused_move_leaves_everything_unchanged()
    {
        var feature = WorkItem.CreateFeature(Project, Author, "Feature", "");

        var result = feature.ChangeStatus(WorkItemStatus.Completed, Author);

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorKind.Conflict, result.Error.Kind);
        Assert.Equal(WorkItemStatus.Draft, feature.Status);
        Assert.Single(feature.StatusHistory);
    }

    [Fact]
    public void A_class_summary_write_from_stale_data_is_refused()
    {
        var cls = ClassProfile.Manual(Project, "Checkout");

        Assert.True(cls.UpdateSummary("first", expectedVersion: 0).IsSuccess);
        var stale = cls.UpdateSummary("second", expectedVersion: 7);

        Assert.Equal(ErrorKind.Conflict, stale.Error?.Kind);
        Assert.Equal("first", cls.Summary);
    }
}
