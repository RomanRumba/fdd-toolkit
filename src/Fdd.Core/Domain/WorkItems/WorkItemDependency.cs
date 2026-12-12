namespace Fdd.Core.Domain.WorkItems;

/// <summary>A work item this one builds on, for example another item's pending schema changes.</summary>
public sealed class WorkItemDependency : Entity, IWorkItemPart
{
    private WorkItemDependency() { }

    internal WorkItemDependency(Guid workItemId, Guid dependsOnId, string? reason)
    {
        if (workItemId == dependsOnId)
            throw new ArgumentException("A work item cannot depend on itself.");
        WorkItemId = workItemId;
        DependsOnId = dependsOnId;
        Reason = reason;
    }

    public Guid WorkItemId { get; private set; }
    public Guid DependsOnId { get; private set; }
    public string? Reason { get; private set; }
}
