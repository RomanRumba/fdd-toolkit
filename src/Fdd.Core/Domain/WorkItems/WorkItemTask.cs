namespace Fdd.Core.Domain.WorkItems;

/// <summary>One step of the ordered task list /design writes and /build works through.</summary>
public sealed class WorkItemTask : Entity, IWorkItemPart
{
    private WorkItemTask() { }

    internal WorkItemTask(Guid workItemId, int order, string title)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        WorkItemId = workItemId;
        Order = order;
        Title = title;
    }

    public Guid WorkItemId { get; private set; }
    public int Order { get; private set; }
    public string Title { get; private set; } = "";
    public WorkItemTaskStatus Status { get; private set; } = WorkItemTaskStatus.Todo;
    public DateTime? CompletedAt { get; private set; }

    internal void SetStatus(WorkItemTaskStatus status, DateTime now)
    {
        Status = status;
        CompletedAt = status is WorkItemTaskStatus.Done or WorkItemTaskStatus.Skipped ? now : null;
    }
}
