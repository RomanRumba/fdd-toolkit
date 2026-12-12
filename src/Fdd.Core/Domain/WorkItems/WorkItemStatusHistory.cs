namespace Fdd.Core.Domain.WorkItems;

/// <summary>One row per status change. Written only by <see cref="WorkItem"/>.</summary>
public sealed class WorkItemStatusHistory : Entity, IWorkItemPart
{
    private WorkItemStatusHistory() { }

    internal WorkItemStatusHistory(Guid workItemId, WorkItemStatus? from, WorkItemStatus to, Guid changedById)
    {
        WorkItemId = workItemId;
        From = from;
        To = to;
        ChangedById = changedById;
    }

    public Guid WorkItemId { get; private set; }
    public WorkItemStatus? From { get; private set; }
    public WorkItemStatus To { get; private set; }
    public Guid ChangedById { get; private set; }
}
