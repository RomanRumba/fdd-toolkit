namespace Fdd.Core.Domain.WorkItems;

/// <summary>A functional or non-functional requirement extracted by /analyze.</summary>
public sealed class WorkItemRequirement : Entity, IWorkItemPart
{
    private WorkItemRequirement() { }

    internal WorkItemRequirement(Guid workItemId, RequirementKind kind, int order, string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        WorkItemId = workItemId;
        Kind = kind;
        Order = order;
        Text = text;
    }

    public Guid WorkItemId { get; private set; }
    public RequirementKind Kind { get; private set; }
    public int Order { get; private set; }
    public string Text { get; private set; } = "";
}
