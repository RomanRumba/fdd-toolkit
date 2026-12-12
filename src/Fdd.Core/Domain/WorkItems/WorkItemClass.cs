namespace Fdd.Core.Domain.WorkItems;

/// <summary>A class the work item touches. One work item can touch several classes.</summary>
public sealed class WorkItemClass : Entity, IWorkItemPart
{
    private WorkItemClass() { }

    internal WorkItemClass(Guid workItemId, Guid classProfileId)
    {
        WorkItemId = workItemId;
        ClassProfileId = classProfileId;
    }

    public Guid WorkItemId { get; private set; }
    public Guid ClassProfileId { get; private set; }
}
